using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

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
        Assert.Equal("1", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_request WHERE task_run_item_id = '{itemId}';"));
    }

    [Fact]
    public async Task Queue_stores_status_and_operation_as_lower_case_text()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);

        await QueueAsync(request);

        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Equal("get", await ScalarAsync($"SELECT operation FROM dc.cosem_request WHERE id = '{request.Id}';"));

        CosemRequest? read = await Store().GetAsync(request.Id, CancellationToken.None);
        Assert.NotNull(read);
        Assert.Equal(CosemRequestStatus.Pending, read.Status);
        Assert.Equal(CosemOperation.Get, read.Operation);
        Assert.Equal(request.DeviceProfileId, read.DeviceProfileId);
        Assert.Equal(request.Obis, read.Obis);
        Assert.Equal(request.Index, read.Index);
    }

    [Fact]
    public async Task Queue_keeps_access_selection()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        const string xml = "<EntryDescriptor><FromEntry Value=\"1\" /><ToEntry Value=\"10\" /></EntryDescriptor>";
        var request = CosemRequest.Queue(
            new DeviceProfileId(Guid.CreateVersion7()), Guid.CreateVersion7(), "LDN-1", Guid.CreateVersion7(), itemId,
            CosemOperation.Get, 7, "1.0.99.1.0.255", 2, null, null, Guid.CreateVersion7(), DateTime.UtcNow, accessSelector: 2, accessXml: xml);

        ErrorOr<CosemRequest> queued = await QueueAsync(request);

        Assert.Equal((byte)2, queued.Value.AccessSelector);
        Assert.Equal(xml, queued.Value.AccessXml);
        CosemRequest? byId = await Store().GetAsync(request.Id, CancellationToken.None);
        Assert.Equal((byte)2, byId?.AccessSelector);
        Assert.Equal(xml, byId?.AccessXml);
        CosemRequest? byItem = await Store().FindByRunItemAsync(itemId, CancellationToken.None);
        Assert.Equal((byte)2, byItem?.AccessSelector);
        Assert.Equal(xml, byItem?.AccessXml);
    }

    [Fact]
    public async Task Queue_without_selection_reads_nulls()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);

        ErrorOr<CosemRequest> queued = await QueueAsync(request);

        Assert.Null(queued.Value.AccessSelector);
        Assert.Null(queued.Value.AccessXml);
        CosemRequest? byItem = await Store().FindByRunItemAsync(itemId, CancellationToken.None);
        Assert.Null(byItem?.AccessSelector);
        Assert.Null(byItem?.AccessXml);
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
        Assert.True(await AnyUnfinishedAsync(profile));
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
        Assert.False(await AnyUnfinishedAsync(profile));
    }

    [Fact]
    public async Task Queue_notifies_dc_cosem_request()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);

        string heard = await HearAsync("dc_cosem_request", request.Id.ToString(), () => QueueAsync(request));

        Assert.Equal(request.Id.ToString(), heard);
    }

    [Fact]
    public async Task Transition_notifies_dc_cosem_result()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        string heard = await HearAsync(
            "dc_cosem_result",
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

            return await attemptScope.ServiceProvider.GetRequiredService<ICosemRequestStore>().QueueAsync(request, CosemTestTimings.Limits, CancellationToken.None);
        }

        // Hold the item's row lock so both attempts are inside QueueAsync together, blocked on it.
        await using var holder = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await holder.OpenAsync();
        await using NpgsqlTransaction hold = await holder.BeginTransactionAsync();
        await Dapper.SqlMapper.ExecuteScalarAsync<Guid>(holder, "SELECT id FROM dc.task_run_items WHERE id = @Id FOR UPDATE;", new { Id = itemId }, hold);

        Task<ErrorOr<CosemRequest>> a = Attempt(first);
        Task<ErrorOr<CosemRequest>> b = Attempt(second);
        await Assert.ThrowsAsync<TimeoutException>(() => Task.WhenAny(a, b).WaitAsync(TimeSpan.FromMilliseconds(500)));

        await hold.CommitAsync();
        ErrorOr<CosemRequest>[] results = await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.All(results, r => Assert.False(r.IsError, r.IsError ? r.FirstError.Code : string.Empty));
        Assert.Equal(results[0].Value.Id, results[1].Value.Id);
        Assert.Equal("1", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_request WHERE task_run_item_id = '{itemId}';"));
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
            () => HearAsync("dc_cosem_request", duplicate.Id.ToString(), () => QueueAsync(duplicate), TimeSpan.FromMilliseconds(700)));
    }

    [Fact]
    public async Task Transition_that_changes_nothing_does_not_notify()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        await Assert.ThrowsAsync<TimeoutException>(
            () => HearAsync(
                "dc_cosem_result",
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
        await ExecuteAsync($"UPDATE dc.cosem_request SET status = 'claimed', claimed_at_utc = now() - interval '10 seconds' WHERE id = '{request.Id}';");

        bool early = await Store().TryFailSilentAsync(request.Id, TimeSpan.FromSeconds(60), "silent", CancellationToken.None);
        Assert.False(early);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));

        string heard = await HearAsync(
            "dc_cosem_result",
            request.Id.ToString(),
            async () => Assert.True(await Store().TryFailSilentAsync(request.Id, TimeSpan.FromSeconds(5), "silent", CancellationToken.None)));

        Assert.Equal(request.Id.ToString(), heard);
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Equal("silent", await ScalarAsync($"SELECT error FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT completed_at_utc::text FROM dc.cosem_request WHERE id = '{request.Id}';"));
    }

    // A claim with no stamp is stamped on first sight (not failed then, whatever the limit) and measured from that stamp.
    [Fact]
    public async Task Fail_silent_stamps_a_claim_without_one_on_first_sight()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);
        await ExecuteAsync($"UPDATE dc.cosem_request SET status = 'claimed', claimed_at_utc = NULL WHERE id = '{request.Id}';");

        bool first = await Store().TryFailSilentAsync(request.Id, TimeSpan.Zero, "silent", CancellationToken.None);

        Assert.False(first);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT claimed_at_utc::text FROM dc.cosem_request WHERE id = '{request.Id}';"));

        Assert.True(await Store().TryFailSilentAsync(request.Id, TimeSpan.Zero, "silent", CancellationToken.None));
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
    }

    // Only a claimed row: a pending one is the unclaimed expiry's business.
    [Fact]
    public async Task Fail_silent_leaves_a_pending_request_alone()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        CosemRequest request = NewRequest(new DeviceProfileId(Guid.CreateVersion7()), itemId);
        await QueueAsync(request);

        Assert.False(await Store().TryFailSilentAsync(request.Id, TimeSpan.Zero, "silent", CancellationToken.None));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT claimed_at_utc::text FROM dc.cosem_request WHERE id = '{request.Id}';"));
    }

    // The host's clock never reaches the row: the Connector's claim measures a request's age against the database's now().
    [Fact]
    public async Task Queue_stamps_requested_at_with_the_database_clock()
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var request = CosemRequest.Queue(
            new DeviceProfileId(Guid.CreateVersion7()), Guid.CreateVersion7(), "LDN-1", Guid.CreateVersion7(), itemId,
            CosemOperation.Get, 3, "1.0.1.8.0.255", 2, "energy", null, Guid.CreateVersion7(), new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        ErrorOr<CosemRequest> queued = await QueueAsync(request);

        Assert.InRange(queued.Value.RequestedAtUtc, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(
            "true",
            await ScalarAsync($"SELECT (requested_at_utc BETWEEN now() - interval '1 minute' AND now())::text FROM dc.cosem_request WHERE id = '{request.Id}';"));
    }

    // I-1: a pending row nobody waits for (its run was cancelled or recovered while Hosts.All was down) expires on the next
    // request for the meter, as "not connected", instead of blocking the meter for good.
    [Fact]
    public async Task Queue_expires_a_stale_pending_request_of_the_profile_and_queues()
    {
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest stale = await QueueNewAsync(profile);
        await ExecuteAsync($"UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{stale.Id}';");

        ErrorOr<CosemRequest> next = await QueueNewOrErrorAsync(profile);

        Assert.False(next.IsError, next.IsError ? next.FirstError.Code : string.Empty);
        Assert.Equal("expired", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{stale.Id}';"));
        Assert.Equal(DeviceProfileTexts.NotConnected.Detail.Default, await ScalarAsync($"SELECT error FROM dc.cosem_request WHERE id = '{stale.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT completed_at_utc::text FROM dc.cosem_request WHERE id = '{stale.Id}';"));
    }

    // I-1 and T9: a claimed row whose Connector died, or whose 5 s shutdown write failed, fails as "Connector stopped
    // answering" on the next request for the meter.
    [Fact]
    public async Task Queue_fails_a_stale_claimed_request_left_by_a_failed_shutdown_write_and_queues()
    {
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest stale = await QueueNewAsync(profile);
        await ExecuteAsync(
            $"UPDATE dc.cosem_request SET status = 'claimed', claimed_by = 'gone:1', claimed_at_utc = now() - interval '1 hour' WHERE id = '{stale.Id}';");

        ErrorOr<CosemRequest> next = await QueueNewOrErrorAsync(profile);

        Assert.False(next.IsError, next.IsError ? next.FirstError.Code : string.Empty);
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{stale.Id}';"));
        Assert.Equal(DeviceProfileTexts.ConnectorSilent.Detail.Default, await ScalarAsync($"SELECT error FROM dc.cosem_request WHERE id = '{stale.Id}';"));
    }

    // A request still inside its windows is someone's: the meter stays busy.
    [Fact]
    public async Task Queue_keeps_a_fresh_claimed_request()
    {
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest fresh = await QueueNewAsync(profile);
        await ExecuteAsync($"UPDATE dc.cosem_request SET status = 'claimed', claimed_by = 'here:1', claimed_at_utc = now() WHERE id = '{fresh.Id}';");

        ErrorOr<CosemRequest> next = await QueueNewOrErrorAsync(profile);

        Assert.True(next.IsError);
        Assert.Equal("Cosem.RequestInProgress", next.FirstError.Code);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{fresh.Id}';"));
    }

    // The start's check sweeps the same way, so the operator is not refused for a request nobody waits for.
    [Fact]
    public async Task AnyUnfinished_sweeps_stale_rows_first_and_notifies()
    {
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest stale = await QueueNewAsync(profile);
        await ExecuteAsync($"UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{stale.Id}';");
        bool unfinished = true;

        string heard = await HearAsync(
            "dc_cosem_result",
            stale.Id.ToString(),
            async () => unfinished = await AnyUnfinishedAsync(profile));

        Assert.Equal(stale.Id.ToString(), heard);
        Assert.False(unfinished);
        Assert.Equal("expired", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{stale.Id}';"));
    }

    // Only the profile asked about is swept.
    [Fact]
    public async Task Sweep_leaves_other_profiles_alone()
    {
        CosemRequest other = await QueueNewAsync(new DeviceProfileId(Guid.CreateVersion7()));
        await ExecuteAsync($"UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{other.Id}';");

        Assert.False(await AnyUnfinishedAsync(new DeviceProfileId(Guid.CreateVersion7())));

        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{other.Id}';"));
    }

    // Queued long ago, but a Connector that reaches its meter's gateway saw it just now: it waits for a slot there.
    [Fact]
    public async Task Touched_pending_request_outlives_the_window()
    {
        CosemRequest request = await QueueNewAsync(new DeviceProfileId(Guid.CreateVersion7()));
        await AgeAsync(request, "requested_at_utc = now() - interval '1 hour', last_seen_at_utc = now() - interval '10 seconds'");

        Assert.False(await Store().TryExpireUnclaimedAsync(request.Id, TimeSpan.FromSeconds(60), CancellationToken.None));
        Assert.Equal("pending", await StatusAsync(request));

        Assert.True(await Store().TryExpireUnclaimedAsync(request.Id, TimeSpan.FromSeconds(5), CancellationToken.None));
        Assert.Equal("expired", await StatusAsync(request));
    }

    [Fact]
    public async Task Touched_claimed_request_is_not_silent()
    {
        CosemRequest request = await QueueNewAsync(new DeviceProfileId(Guid.CreateVersion7()));
        await AgeAsync(request, "status = 'claimed', claimed_at_utc = now() - interval '1 hour', last_seen_at_utc = now() - interval '10 seconds'");

        Assert.False(await Store().TryFailSilentAsync(request.Id, TimeSpan.FromSeconds(60), "silent", CancellationToken.None));
        Assert.Equal("claimed", await StatusAsync(request));

        Assert.True(await Store().TryFailSilentAsync(request.Id, TimeSpan.FromSeconds(5), "silent", CancellationToken.None));
        Assert.Equal("failed", await StatusAsync(request));
    }

    // Rows of an older version, and every direct meter's, have no last_seen_at_utc.
    [Fact]
    public async Task Untouched_rows_expire_as_before()
    {
        CosemRequest pending = await QueueNewAsync(new DeviceProfileId(Guid.CreateVersion7()));
        CosemRequest claimed = await QueueNewAsync(new DeviceProfileId(Guid.CreateVersion7()));
        await AgeAsync(pending, "requested_at_utc = now() - interval '10 seconds'");
        await AgeAsync(claimed, "status = 'claimed', claimed_at_utc = now() - interval '10 seconds'");

        Assert.False(await Store().TryExpireUnclaimedAsync(pending.Id, TimeSpan.FromSeconds(60), CancellationToken.None));
        Assert.True(await Store().TryExpireUnclaimedAsync(pending.Id, TimeSpan.FromSeconds(5), CancellationToken.None));
        Assert.False(await Store().TryFailSilentAsync(claimed.Id, TimeSpan.FromSeconds(60), "silent", CancellationToken.None));
        Assert.True(await Store().TryFailSilentAsync(claimed.Id, TimeSpan.FromSeconds(5), "silent", CancellationToken.None));
        Assert.Equal(DeviceProfileTexts.NotConnected.Detail.Default, await ScalarAsync($"SELECT error FROM dc.cosem_request WHERE id = '{pending.Id}';"));
    }

    [Fact]
    public async Task Sweep_uses_the_same_rule()
    {
        var waiting = new DeviceProfileId(Guid.CreateVersion7());
        var running = new DeviceProfileId(Guid.CreateVersion7());
        CosemRequest pending = await QueueNewAsync(waiting);
        CosemRequest claimed = await QueueNewAsync(running);
        await AgeAsync(pending, "requested_at_utc = now() - interval '1 hour', last_seen_at_utc = now()");
        await AgeAsync(claimed, "status = 'claimed', claimed_at_utc = now() - interval '1 hour', last_seen_at_utc = now()");

        Assert.True(await AnyUnfinishedAsync(waiting));
        Assert.True(await AnyUnfinishedAsync(running));

        await AgeAsync(pending, "last_seen_at_utc = now() - interval '1 minute'");
        await AgeAsync(claimed, "last_seen_at_utc = now() - interval '1 minute'");

        Assert.False(await AnyUnfinishedAsync(waiting));
        Assert.False(await AnyUnfinishedAsync(running));
        Assert.Equal(("expired", "failed"), (await StatusAsync(pending), await StatusAsync(claimed)));
    }

    // By the link the profile has when the request ends, whoever ends it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Expired_request_of_a_meter_under_a_gateway_names_the_gateway_connection(bool swept)
    {
        await using var profiles = new CosemTestProfiles();
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        await profiles.InsertAsync(profile.Value, "Q" + Guid.CreateVersion7().ToString("N")[^15..], Guid.CreateVersion7());
        CosemRequest request = await QueueNewAsync(profile);
        await AgeAsync(request, "requested_at_utc = now() - interval '1 hour'");

        Assert.True(swept
            ? !await AnyUnfinishedAsync(profile)
            : await Store().TryExpireUnclaimedAsync(request.Id, TimeSpan.FromSeconds(5), CancellationToken.None));

        Assert.Equal("The gateway of this meter is not connected.", await ScalarAsync($"SELECT error FROM dc.cosem_request WHERE id = '{request.Id}';"));
    }

    public void Dispose() => scope.Dispose();

    private static Task AgeAsync(CosemRequest request, string set) => ExecuteAsync($"UPDATE dc.cosem_request SET {set} WHERE id = '{request.Id}';");

    private Task<string?> StatusAsync(CosemRequest request) => ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';");

    private async Task<CosemRequest> QueueNewAsync(DeviceProfileId profile)
    {
        ErrorOr<CosemRequest> queued = await QueueNewOrErrorAsync(profile);
        Assert.False(queued.IsError, queued.IsError ? queued.FirstError.Code : string.Empty);
        return queued.Value;
    }

    private async Task<ErrorOr<CosemRequest>> QueueNewOrErrorAsync(DeviceProfileId profile)
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        return await QueueAsync(NewRequest(profile, itemId));
    }

    private Task<bool> AnyUnfinishedAsync(DeviceProfileId profile) => Store().AnyUnfinishedAsync(profile, CosemTestTimings.Limits, CancellationToken.None);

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

    private async Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request) => await Store().QueueAsync(request, CosemTestTimings.Limits, CancellationToken.None);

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
