using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Notifications;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The result signal: a committed result transition wakes whoever waits for it, and the listener survives a lost connection.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemResultListenerTests(SerginWebApiFactory<Program> factory) : IDisposable
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    private readonly IServiceScope scope = factory.Services.CreateScope();

    [Fact]
    public async Task Result_notification_wakes_waiter()
    {
        await ListenerReadyAsync();
        CosemRequest request = await QueueClaimedAsync();
        ICosemResultSignal signal = factory.Services.GetRequiredService<ICosemResultSignal>();

        Task wait = signal.WaitAsync(request.Id, Generous, CancellationToken.None);
        var watch = Stopwatch.StartNew();
        await Complete(request);
        await wait;

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"Woke after {watch.Elapsed}.");
    }

    [Fact]
    public async Task Subscriber_sees_result()
    {
        await ListenerReadyAsync();
        CosemRequest request = await QueueClaimedAsync();
        ICosemResultSignal signal = factory.Services.GetRequiredService<ICosemResultSignal>();
        var seen = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);

        using IDisposable subscription = signal.Subscribe(id =>
        {
            if (id == request.Id)
            {
                seen.TrySetResult(id);
            }
        });
        await Complete(request);

        Assert.Equal(request.Id, await seen.Task.WaitAsync(Generous));
    }

    // Two pages (or one handler subscribed twice) each hold their own subscription: disposing one keeps the other.
    [Fact]
    public void Same_handler_subscribed_twice_unsubscribes_independently()
    {
        var signal = new CosemResultSignal();
        int calls = 0;
        Action<Guid> handler = _ => Interlocked.Increment(ref calls);

        IDisposable first = signal.Subscribe(handler);
        using IDisposable second = signal.Subscribe(handler);
        first.Dispose();
        signal.Raise(Guid.CreateVersion7());

        Assert.Equal(1, Volatile.Read(ref calls));
    }

    /// <summary>
    /// A subscriber is called under the culture it subscribed in, not the listener's: the COSEM page subscribes in the
    /// viewer's language, while the listener raises on a worker thread in the host's default one. Without this a Run
    /// re-rendered the page in the default language when its result came in.
    /// </summary>
    [Fact]
    public async Task Subscriber_runs_under_its_own_culture()
    {
        var signal = new CosemResultSignal();
        CultureInfo heardCulture = CultureInfo.InvariantCulture;
        CultureInfo heardUiCulture = CultureInfo.InvariantCulture;
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;
        IDisposable subscription;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fa");
            subscription = signal.Subscribe(_ =>
            {
                heardCulture = CultureInfo.CurrentCulture;
                heardUiCulture = CultureInfo.CurrentUICulture;
            });
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }

        using (subscription)
        {
            await Task.Run(() =>
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
                signal.Raise(Guid.CreateVersion7());
            });
        }

        Assert.Equal("fa", heardCulture.Name);
        Assert.Equal("fa", heardUiCulture.Name);
    }

    [Fact]
    public async Task Waiter_times_out_without_throwing()
    {
        ICosemResultSignal signal = factory.Services.GetRequiredService<ICosemResultSignal>();

        var watch = Stopwatch.StartNew();
        await signal.WaitAsync(Guid.CreateVersion7(), TimeSpan.FromMilliseconds(200), CancellationToken.None);

        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(150), $"Returned after {watch.Elapsed}.");
    }

    [Fact]
    public async Task Listener_reconnects_after_backend_terminated()
    {
        CosemResultListener listener = await ListenerReadyAsync();
        int before = listener.Listens;

        await TerminateListenerBackendAsync();
        await WaitUntilAsync(() => listener.Listens > before);

        CosemRequest request = await QueueClaimedAsync();
        ICosemResultSignal signal = factory.Services.GetRequiredService<ICosemResultSignal>();
        Task wait = signal.WaitAsync(request.Id, Generous, CancellationToken.None);
        var watch = Stopwatch.StartNew();
        await Complete(request);
        await wait;

        Assert.True(watch.Elapsed < Generous, $"Heard after {watch.Elapsed}.");
    }

    public void Dispose() => scope.Dispose();

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(Generous);
        while (!condition())
        {
            await Task.Delay(50, timeout.Token);
        }
    }

    private async Task<CosemResultListener> ListenerReadyAsync()
    {
        CosemResultListener listener = factory.Services.GetServices<IHostedService>().OfType<CosemResultListener>().Single();
        await listener.Ready.WaitAsync(Generous);

        return listener;
    }

    private async Task<CosemRequest> QueueClaimedAsync()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var request = CosemRequest.Queue(
            new DeviceProfileId(Guid.CreateVersion7()), Guid.CreateVersion7(), "LDN-1", Guid.CreateVersion7(), itemId,
            CosemOperation.Get, 3, "1.0.1.8.0.255", 2, "energy", null, Guid.CreateVersion7(), DateTime.UtcNow);
        ICosemRequestStore store = scope.ServiceProvider.GetRequiredService<ICosemRequestStore>();
        Assert.False((await store.QueueAsync(request, CosemTestTimings.Limits, CancellationToken.None)).IsError);
        Assert.True(await store.TryTransitionAsync(request.Id, CosemRequestStatus.Pending, CosemRequestStatus.Claimed, null, CancellationToken.None));

        return request;
    }

    private async Task Complete(CosemRequest request) =>
        Assert.True(await scope.ServiceProvider.GetRequiredService<ICosemRequestStore>()
            .TryTransitionAsync(request.Id, CosemRequestStatus.Claimed, CosemRequestStatus.Succeeded, null, CancellationToken.None));

    private static async Task TerminateListenerBackendAsync()
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        await using NpgsqlCommand command = connection.CreateCommand();
        command.CommandText = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE application_name = @name;";
        command.Parameters.AddWithValue("name", PgChannelListener.ApplicationNameFor(CosemRequestStore.ResultChannel));
        await command.ExecuteNonQueryAsync();
    }
}
