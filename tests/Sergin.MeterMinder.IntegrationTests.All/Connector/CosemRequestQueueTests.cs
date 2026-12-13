using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Sergin.MeterMinder.Connector.Application.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The Connector side of <c>cn.cosem_request</c>: claim, complete and release, each conditional on the status it expects.
/// Every test queues rows for logical device names of its own and claims only those, since the host is shared.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemRequestQueueTests(SerginWebApiFactory<Program> factory) : IAsyncDisposable
{
    private static readonly TimeSpan NotifyTimeout = TimeSpan.FromSeconds(5);

    private readonly CosemRequestQueue queue = new(
        Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!, CosemTestTimings.Limits.Unclaimed, NullLogger<CosemRequestQueue>.Instance);

    [Fact]
    public async Task Claims_only_listed_names()
    {
        string listed = NewName();
        string other = NewName();
        CosemRequest mine = await QueueAsync(listed);
        CosemRequest theirs = await QueueAsync(other);

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([listed], "test-claimer", 32, CancellationToken.None);

        CosemWork work = Assert.Single(claimed);
        Assert.Equal(mine.Id, work.Id);
        Assert.Equal(listed, work.LogicalDeviceName);
        Assert.Equal(CosemOperation.Get, work.Operation);
        Assert.Equal((ushort)8, work.ClassId);
        Assert.Equal("0-0:1.0.0.255", work.Obis);
        Assert.Equal((byte)2, work.Index);
        Assert.Null(work.ValueXml);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{mine.Id}';"));
        Assert.Equal("test-claimer", await ScalarAsync($"SELECT claimed_by FROM cn.cosem_request WHERE id = '{mine.Id}';"));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{theirs.Id}';"));
    }

    // The claim is stamped with the database's now(), the clock the task runner measures silence on.
    [Fact]
    public async Task Claim_stamps_the_database_clock()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);

        await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);

        Assert.Equal(
            "true",
            await ScalarAsync(
                $"SELECT (claimed_at_utc BETWEEN now() - interval '1 minute' AND now())::text FROM cn.cosem_request WHERE id = '{request.Id}';"));
    }

    [Fact]
    public async Task Claim_takes_at_most_max_oldest_first()
    {
        string[] names = [NewName(), NewName(), NewName()];
        var requests = new List<CosemRequest>();
        foreach (string name in names)
        {
            requests.Add(await QueueAsync(name));
        }

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync(names, "test-claimer", 2, CancellationToken.None);

        Assert.Equal([requests[0].Id, requests[1].Id], claimed.Select(w => w.Id));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{requests[2].Id}';"));
    }

    [Fact]
    public async Task Two_claimers_never_share_a_row()
    {
        string[] names = [.. Enumerable.Range(0, 20).Select(_ => NewName())];
        var ids = new List<Guid>();
        foreach (string name in names)
        {
            ids.Add((await QueueAsync(name)).Id);
        }

        await using var other = new CosemRequestQueue(
            Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!, CosemTestTimings.Limits.Unclaimed, NullLogger<CosemRequestQueue>.Instance);

        IReadOnlyList<CosemWork>[] claims = await Task.WhenAll(
            Task.Run(() => queue.ClaimAsync(names, "claimer-a", 32, CancellationToken.None)),
            Task.Run(() => other.ClaimAsync(names, "claimer-b", 32, CancellationToken.None)));

        Assert.Empty(claims[0].Select(w => w.Id).Intersect(claims[1].Select(w => w.Id)));
        Assert.Equal(ids.Order(), claims[0].Concat(claims[1]).Select(w => w.Id).Order());
    }

    [Fact]
    public async Task Release_returns_to_pending()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);

        bool released = await queue.ReleaseAsync(request.Id, "test-claimer", CancellationToken.None);

        Assert.True(released);
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT claimed_by FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT claimed_at_utc::text FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.False(await queue.ReleaseAsync(request.Id, "test-claimer", CancellationToken.None));

        CosemWork again = Assert.Single(await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None));
        Assert.Equal(request.Id, again.Id);
    }

    [Fact]
    public async Task Complete_writes_the_result_and_notifies()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);

        string heard = await HearAsync(
            "cn_cosem_result",
            request.Id.ToString(),
            async () => Assert.True(await queue.CompleteAsync(
                request.Id, "test-claimer", succeeded: false, "UndefinedObject", resultXml: null, error: null, CancellationToken.None)));

        Assert.Equal(request.Id.ToString(), heard);
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Equal("UndefinedObject", await ScalarAsync($"SELECT result_code FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT completed_at_utc::text FROM cn.cosem_request WHERE id = '{request.Id}';"));
    }

    // The task runner expired the row first: the Connector's late answer is ignored.
    [Fact]
    public async Task Complete_after_expiry_changes_nothing()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);
        await ExecuteAsync($"UPDATE cn.cosem_request SET status = 'expired', error = 'expired' WHERE id = '{request.Id}';");

        bool completed = await queue.CompleteAsync(
            request.Id, "test-claimer", succeeded: true, resultCode: null, "<OctetString Value=\"00\" />", error: null, CancellationToken.None);

        Assert.False(completed);
        Assert.Equal("expired", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT result_xml FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.False(await queue.ReleaseAsync(request.Id, "test-claimer", CancellationToken.None));
    }

    // A request queued by the task side wakes the waiting worker before its poll interval.
    [Fact]
    public async Task Queued_request_wakes_the_waiter()
    {
        await queue.WaitForWorkAsync(TimeSpan.Zero, CancellationToken.None);
        await queue.ListenerReady.WaitAsync(NotifyTimeout);

        Task wait = queue.WaitForWorkAsync(TimeSpan.FromSeconds(30), CancellationToken.None);
        await QueueAsync(NewName());

        await wait.WaitAsync(NotifyTimeout);
    }

    // I-1: a pending row older than the unclaimed window is never sent, measured on the database's clock: its task gave up
    // on it (or is gone), so a meter dialling in hours later must not carry out a stale SET or ACTION.
    [Fact]
    public async Task Claim_skips_a_pending_request_older_than_the_unclaimed_window()
    {
        string name = NewName();
        CosemRequest stale = await QueueAsync(name);
        await ExecuteAsync($"UPDATE cn.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{stale.Id}';");

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);

        Assert.Empty(claimed);
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{stale.Id}';"));
    }

    // A run cancelled while its request was pending: the cancelled row, and a pending row its runner never got to cancel
    // (Hosts.All stopped first), are never claimed afterwards.
    [Fact]
    public async Task Cancelled_pending_request_is_never_claimed_afterwards()
    {
        string cancelledName = NewName();
        string orphanName = NewName();
        CosemRequest cancelled = await QueueAsync(cancelledName);
        CosemRequest orphan = await QueueAsync(orphanName);
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<ICosemRequestStore>().TryTransitionAsync(
                cancelled.Id, CosemRequestStatus.Pending, CosemRequestStatus.Cancelled, null, CancellationToken.None));
        }

        await ExecuteAsync($"UPDATE cn.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{orphan.Id}';");

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([cancelledName, orphanName], "test-claimer", 32, CancellationToken.None);

        Assert.Empty(claimed);
        Assert.Equal("cancelled", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{cancelled.Id}';"));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{orphan.Id}';"));
    }

    // M-1: after the meter's lock is taken, the send starts only while the row is still claimed by this worker; starting
    // restamps the claim, so the silence clock counts from the real start of the send.
    [Fact]
    public async Task Start_needs_the_row_still_claimed_by_this_claimer_and_restamps_the_claim()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);
        await ExecuteAsync($"UPDATE cn.cosem_request SET claimed_at_utc = now() - interval '1 minute' WHERE id = '{request.Id}';");

        Assert.False(await queue.StartAsync(request.Id, "other-claimer", CancellationToken.None));
        Assert.True(await queue.StartAsync(request.Id, "test-claimer", CancellationToken.None));
        Assert.Equal(
            "true",
            await ScalarAsync($"SELECT (claimed_at_utc > now() - interval '30 seconds')::text FROM cn.cosem_request WHERE id = '{request.Id}';"));

        await ExecuteAsync($"UPDATE cn.cosem_request SET status = 'failed', error = 'silent' WHERE id = '{request.Id}';");
        Assert.False(await queue.StartAsync(request.Id, "test-claimer", CancellationToken.None));
    }

    // M-2: only the claimer completes or hands back its row.
    [Fact]
    public async Task Complete_and_release_by_another_claimer_change_nothing()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], "test-claimer", 32, CancellationToken.None);

        Assert.False(await queue.CompleteAsync(request.Id, "other-claimer", true, null, null, null, CancellationToken.None));
        Assert.False(await queue.ReleaseAsync(request.Id, "other-claimer", CancellationToken.None));

        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM cn.cosem_request WHERE id = '{request.Id}';"));
        Assert.True(await queue.CompleteAsync(request.Id, "test-claimer", true, null, null, null, CancellationToken.None));
    }

    public async ValueTask DisposeAsync() => await queue.DisposeAsync();

    private static string NewName() => "Q" + Guid.CreateVersion7().ToString("N")[^15..];

    private async Task<CosemRequest> QueueAsync(string logicalDeviceName)
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var request = CosemRequest.Queue(
            new DeviceProfileId(Guid.CreateVersion7()), Guid.CreateVersion7(), logicalDeviceName, Guid.CreateVersion7(), itemId,
            CosemOperation.Get, 8, "0-0:1.0.0.255", 2, "clock.time.get", null, Guid.CreateVersion7(), DateTime.UtcNow);

        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<CosemRequest> queued = await scope.ServiceProvider.GetRequiredService<ICosemRequestStore>()
            .QueueAsync(request, CosemTestTimings.Limits, CancellationToken.None);
        Assert.False(queued.IsError);

        // Distinct request times, so oldest-first is observable.
        await Task.Delay(5);
        return queued.Value;
    }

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

    /// <summary>Listens on <paramref name="channel"/>, runs <paramref name="act"/>, and returns once <paramref name="expected"/> arrives.</summary>
    private static async Task<string> HearAsync(string channel, string expected, Func<Task> act)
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

        await act();

        using var timeout = new CancellationTokenSource(NotifyTimeout);
        while (!heard.Task.IsCompleted)
        {
            await connection.WaitAsync(timeout.Token);
        }

        return await heard.Task;
    }
}
