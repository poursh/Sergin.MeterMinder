using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.MeterMinder.Connector.Application.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The task side of the COSEM request table: idempotent queueing, one unfinished request per meter, guarded transitions and notifications.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemRequestStoreTests(SerginWebApiFactory<Program> factory) : IDisposable
{
    private readonly IServiceScope scope = factory.Services.CreateScope();

    private static readonly TimeSpan NotifyTimeout = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task Queue_twice_for_one_run_item_keeps_one_row()
    {
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest first = NewRequest(profile, itemId);
        CosemRequest second = NewRequest(profile, itemId);

        ErrorOr<CosemRequest> one = await QueueAsync(first);
        ErrorOr<CosemRequest> two = await QueueAsync(second);

        Assert.False(one.IsError);
        Assert.False(two.IsError);
        Assert.Equal(first.Id, one.Value.Id);
        Assert.Equal(first.Id, two.Value.Id);
        Assert.Equal(runId, two.Value.TaskRunId);
        Assert.Equal("1", await ScalarAsync($"SELECT count(*)::text FROM cn.cosem_request WHERE task_run_item_id = '{itemId}';"));
    }

    [Fact]
    public async Task Queue_stores_status_and_operation_as_lower_case_text()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);

        await QueueAsync(request);

        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Equal("get", await ScalarAsync($"SELECT operation FROM cn.cosem_request WHERE id = '{request.Id}';"));

        CosemRequest? read = await Store().GetAsync(request.Id, CancellationToken.None);
        Assert.NotNull(read);
        Assert.Equal(CosemRequestStatus.Pending, read.Status);
        Assert.Equal(CosemOperation.Get, read.Operation);
        Assert.Equal(request.DeviceProfileId, read.DeviceProfileId);
        Assert.Equal(request.Obis, read.Obis);
        Assert.Equal(request.Index, read.Index);
    }

    [Fact]
    public async Task Queue_second_unfinished_for_profile_is_RequestInProgress()
    {
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        (_, Guid firstItem) = await CosemTestRuns.CreateItemAsync(factory.Services);
        (_, Guid secondItem) = await CosemTestRuns.CreateItemAsync(factory.Services);
        Assert.False((await QueueAsync(NewRequest(profile, firstItem))).IsError);

        ErrorOr<CosemRequest> second = await QueueAsync(NewRequest(profile, secondItem));

        Assert.True(second.IsError);
        Assert.Equal("Cosem.RequestInProgress", second.FirstError.Code);
        Assert.Equal(ErrorType.Conflict, second.FirstError.Type);
        Assert.True(await Store().AnyUnfinishedAsync(profile, CancellationToken.None));
    }

    [Fact]
    public async Task Transition_from_wrong_status_changes_nothing()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        bool changed = await Store().TryTransitionAsync(
            request.Id, CosemRequestStatus.Claimed, CosemRequestStatus.Succeeded, null, CancellationToken.None);

        Assert.False(changed);
        CosemRequest? read = await Store().GetAsync(request.Id, CancellationToken.None);
        Assert.Equal(CosemRequestStatus.Pending, read!.Status);
        Assert.Null(read.CompletedAtUtc);
    }

    [Fact]
    public async Task Transition_to_final_status_sets_completed_and_frees_the_profile()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest request = NewRequest(profile, itemId);
        await QueueAsync(request);

        bool changed = await Store().TryTransitionAsync(
            request.Id, CosemRequestStatus.Pending, CosemRequestStatus.Expired, "No Connector took it.", CancellationToken.None);

        Assert.True(changed);
        CosemRequest? read = await Store().GetAsync(request.Id, CancellationToken.None);
        Assert.Equal(CosemRequestStatus.Expired, read!.Status);
        Assert.Equal("No Connector took it.", read.Error);
        Assert.NotNull(read.CompletedAtUtc);
        Assert.False(await Store().AnyUnfinishedAsync(profile, CancellationToken.None));
    }

    [Fact]
    public async Task Queue_notifies_cn_cosem_request()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);

        string heard = await HearAsync("cn_cosem_request", request.Id.ToString(), () => QueueAsync(request));

        Assert.Equal(request.Id.ToString(), heard);
    }

    [Fact]
    public async Task Transition_notifies_cn_cosem_result()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        string heard = await HearAsync(
            "cn_cosem_result",
            request.Id.ToString(),
            () => Store().TryTransitionAsync(
                request.Id, CosemRequestStatus.Pending, CosemRequestStatus.Cancelled, null, CancellationToken.None));

        Assert.Equal(request.Id.ToString(), heard);
    }

    [Fact]
    public async Task Concurrent_queue_for_one_run_item_returns_the_same_row()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest first = NewRequest(profile, itemId);
        CosemRequest second = NewRequest(profile, itemId);

        // Each attempt gets its own scope and connection.
        async Task<ErrorOr<CosemRequest>> Attempt(CosemRequest request)
        {
            using IServiceScope attemptScope = factory.Services.CreateScope();

            return await attemptScope.ServiceProvider.GetRequiredService<ICosemRequestStore>().QueueAsync(request, CancellationToken.None);
        }

        // Hold the item's row lock so both attempts are inside QueueAsync together, blocked on it.
        await using var holder = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await holder.OpenAsync();
        await using NpgsqlTransaction hold = await holder.BeginTransactionAsync();
        await Dapper.SqlMapper.ExecuteScalarAsync<Guid>(holder, "SELECT id FROM cn.task_run_items WHERE id = @Id FOR UPDATE;", new { Id = itemId }, hold);

        Task<ErrorOr<CosemRequest>> a = Attempt(first);
        Task<ErrorOr<CosemRequest>> b = Attempt(second);
        await Assert.ThrowsAsync<TimeoutException>(() => Task.WhenAny(a, b).WaitAsync(TimeSpan.FromMilliseconds(500)));

        await hold.CommitAsync();
        ErrorOr<CosemRequest>[] results = await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(results, r => Assert.False(r.IsError, r.IsError ? r.FirstError.Code : string.Empty));
        Assert.Equal(results[0].Value.Id, results[1].Value.Id);
        Assert.Equal("1", await ScalarAsync($"SELECT count(*)::text FROM cn.cosem_request WHERE task_run_item_id = '{itemId}';"));
    }

    [Fact]
    public async Task Queue_for_unknown_run_item_is_RunItemNotFound()
    {
        ErrorOr<CosemRequest> result = await QueueAsync(NewRequest(new DeviceProfileId(Guid.CreateVersion7()), Guid.CreateVersion7()));

        Assert.True(result.IsError);
        Assert.Equal("Cosem.RunItemNotFound", result.FirstError.Code);
    }

    [Fact]
    public async Task Duplicate_queue_does_not_notify()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest first = NewRequest(profile, itemId);
        await QueueAsync(first);
        CosemRequest duplicate = NewRequest(profile, itemId);

        // The duplicate's own id is never sent: it was never inserted.
        await Assert.ThrowsAsync<TimeoutException>(
            () => HearAsync("cn_cosem_request", duplicate.Id.ToString(), () => QueueAsync(duplicate), TimeSpan.FromMilliseconds(700)));
    }

    [Fact]
    public async Task Transition_that_changes_nothing_does_not_notify()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        await Assert.ThrowsAsync<TimeoutException>(
            () => HearAsync(
                "cn_cosem_result",
                request.Id.ToString(),
                () => Store().TryTransitionAsync(
                    request.Id, CosemRequestStatus.Claimed, CosemRequestStatus.Succeeded, null, CancellationToken.None),
                TimeSpan.FromMilliseconds(700)));
    }

    // Measured on the database's clock only: a claim 10 s old (by the database's now()) is silent after a 5 s limit and
    // not after a 60 s one; the failure notifies.
    [Fact]
    public async Task Fail_silent_compares_the_claim_with_the_database_clock()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);
        await ExecuteAsync($"UPDATE cn.cosem_request SET status = 'claimed', claimed_at_utc = now() - interval '10 seconds' WHERE id = '{request.Id}';");

        bool early = await Store().TryFailSilentAsync(request.Id, TimeSpan.FromSeconds(60), "silent", CancellationToken.None);
        Assert.False(early);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));

        string heard = await HearAsync(
            "cn_cosem_result",
            request.Id.ToString(),
            async () => Assert.True(await Store().TryFailSilentAsync(request.Id, TimeSpan.FromSeconds(5), "silent", CancellationToken.None)));

        Assert.Equal(request.Id.ToString(), heard);
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Equal("silent", await ScalarAsync($"SELECT error FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT completed_at_utc::text FROM cn.cosem_request WHERE id = '{request.Id}';"));
    }

    // A claim with no stamp is stamped on first sight (not failed then, whatever the limit) and measured from that stamp.
    [Fact]
    public async Task Fail_silent_stamps_a_claim_without_one_on_first_sight()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);
        await ExecuteAsync($"UPDATE cn.cosem_request SET status = 'claimed', claimed_at_utc = NULL WHERE id = '{request.Id}';");

        bool first = await Store().TryFailSilentAsync(request.Id, TimeSpan.Zero, "silent", CancellationToken.None);

        Assert.False(first);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT claimed_at_utc::text FROM cn.cosem_request WHERE id = '{request.Id}';"));

        Assert.True(await Store().TryFailSilentAsync(request.Id, TimeSpan.Zero, "silent", CancellationToken.None));
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
    }

    // Only a claimed row: a pending one is the unclaimed expiry's business.
    [Fact]
    public async Task Fail_silent_leaves_a_pending_request_alone()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        Assert.False(await Store().TryFailSilentAsync(request.Id, TimeSpan.Zero, "silent", CancellationToken.None));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT claimed_at_utc::text FROM cn.cosem_request WHERE id = '{request.Id}';"));
    }

    public void Dispose() => scope.Dispose();

    private static async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        await using NpgsqlCommand command = connection.CreateCommand();
#pragma warning disable CA2100, S2077 // Test SQL built from a request id this class created.
        command.CommandText = sql;
#pragma warning restore CA2100, S2077
        await command.ExecuteNonQueryAsync();
    }

    private ICosemRequestStore Store() => scope.ServiceProvider.GetRequiredService<ICosemRequestStore>();

    private async Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request) => await Store().QueueAsync(request, CancellationToken.None);

    private static CosemRequest NewRequest(DeviceProfileId profile, Guid runItemId) =>
        CosemRequest.Queue(
            profile, Guid.CreateVersion7(), "LDN-1", Guid.CreateVersion7(), runItemId, CosemOperation.Get, 3, "1.0.1.8.0.255", 2,
            "energy", null, Guid.CreateVersion7(), DateTime.UtcNow);

    /// <summary>
    /// Listens on <paramref name="channel"/> over a raw connection, runs <paramref name="act"/>, and returns the payload once
    /// <paramref name="expected"/> arrives (other tests' ids are ignored); it fails after two seconds.
    /// </summary>
    private static async Task<string> HearAsync(string channel, string expected, Func<Task> act, TimeSpan? timeout = null)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        await using (NpgsqlCommand listen = connection.CreateCommand())
        {
#pragma warning disable CA2100 // A channel name this class passes as a literal.
            listen.CommandText = $"LISTEN {channel};";
#pragma warning restore CA2100
            await listen.ExecuteNonQueryAsync();
        }

        var heard = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Notification += (_, e) =>
        {
            if (e.Payload == expected)
            {
                heard.TrySetResult(e.Payload);
            }
        };
        using var stop = new CancellationTokenSource();
        var pump = Task.Run(
            async () =>
            {
                try
                {
                    while (true)
                    {
                        await connection.WaitAsync(stop.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // The test is over.
                }
            });

        try
        {
            await act();

            return await heard.Task.WaitAsync(timeout ?? NotifyTimeout);
        }
        finally
        {
            await stop.CancelAsync();
            await pump;
        }
    }

    private async Task<string?> ScalarAsync(string sql)
    {
        using IServiceScope readScope = factory.Services.CreateScope();
        using DbConnection connection = await readScope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A statement built from a Guid this test made.
        command.CommandText = sql;
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync() as string;
    }
}
