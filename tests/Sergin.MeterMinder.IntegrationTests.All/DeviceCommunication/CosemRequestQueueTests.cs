using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connector side of <c>dc.cosem_request</c>: claim, complete and release, each conditional on the status it expects.
/// Every test queues rows for logical device names of its own and claims only those, since the host is shared.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemRequestQueueTests(SerginWebApiFactory<Program> factory) : IAsyncDisposable
{
    private static readonly TimeSpan NotifyTimeout = TimeSpan.FromSeconds(5);

    private readonly CosemRequestQueue queue = new(
        Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!, CosemTestTimings.Limits.Unclaimed, NullLogger<CosemRequestQueue>.Instance);

    private readonly CosemTestProfiles profiles = new();

    [Fact]
    public async Task Claims_only_listed_names()
    {
        string listed = NewName();
        string other = NewName();
        CosemRequest mine = await QueueAsync(listed);
        CosemRequest theirs = await QueueAsync(other);

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([listed], [], "test-claimer", 32, CancellationToken.None);

        CosemWork work = Assert.Single(claimed);
        Assert.Equal(mine.Id, work.Id);
        Assert.Equal(listed, work.LogicalDeviceName);
        Assert.Equal(CosemOperation.Get, work.Operation);
        Assert.Equal((ushort)8, work.ClassId);
        Assert.Equal("0-0:1.0.0.255", work.Obis);
        Assert.Equal((byte)2, work.Index);
        Assert.Null(work.ValueXml);
        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{mine.Id}';"));
        Assert.Equal("test-claimer", await ScalarAsync($"SELECT claimed_by FROM dc.cosem_request WHERE id = '{mine.Id}';"));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{theirs.Id}';"));
    }

    // A profile buffer read by entries: the claimed work carries the selector and its parameters as queued.
    [Fact]
    public async Task Claim_carries_the_access_selection()
    {
        string name = NewName();
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByEntry(95, 96));
        CosemRequest request = await QueueAsync(name, null, 7, "1-0:99.1.0.255", 2, selector, parameters);

        CosemWork work = Assert.Single(await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None));

        Assert.Equal(request.Id, work.Id);
        Assert.Equal(CosemAccessSelection.Entry, work.AccessSelector);
        Assert.Equal(parameters, work.AccessXml);
    }

    // The Connector finds by it what in the answer is secret.
    [Fact]
    public async Task A_claim_names_the_devices_standard()
    {
        (Guid dcu, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        await QueueAsync(number, new DeviceProfileId(dcu), 1, "0-0:96.50.30.255", 2);
        string unknown = NewName();
        await QueueAsync(unknown);

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([number, unknown], [], "test-claimer", 32, CancellationToken.None);

        Assert.Equal(["goldcard-dcu", null], claimed.Select(work => work.Standard));
        Assert.All(claimed, work => Assert.False(work.ValueIsProtected));
    }

    [Fact]
    public async Task Claim_of_a_plain_get_has_no_access_selection()
    {
        string name = NewName();
        await QueueAsync(name);

        CosemWork work = Assert.Single(await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None));

        Assert.Null(work.AccessSelector);
        Assert.Null(work.AccessXml);
    }

    // The claim is stamped with the database's now(), the clock the task runner measures silence on.
    [Fact]
    public async Task Claim_stamps_the_database_clock()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);

        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);

        Assert.Equal(
            "true",
            await ScalarAsync(
                $"SELECT (claimed_at_utc BETWEEN now() - interval '1 minute' AND now())::text FROM dc.cosem_request WHERE id = '{request.Id}';"));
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

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync(names, [], "test-claimer", 2, CancellationToken.None);

        Assert.Equal([requests[0].Id, requests[1].Id], claimed.Select(w => w.Id));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{requests[2].Id}';"));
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
            Task.Run(() => queue.ClaimAsync(names, [], "claimer-a", 32, CancellationToken.None)),
            Task.Run(() => other.ClaimAsync(names, [], "claimer-b", 32, CancellationToken.None)));

        Assert.Empty(claims[0].Select(w => w.Id).Intersect(claims[1].Select(w => w.Id)));
        Assert.Equal(ids.Order(), claims[0].Concat(claims[1]).Select(w => w.Id).Order());
    }

    [Fact]
    public async Task Release_returns_to_pending()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);

        bool released = await queue.ReleaseAsync(request.Id, "test-claimer", CancellationToken.None);

        Assert.True(released);
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT claimed_by FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT claimed_at_utc::text FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.False(await queue.ReleaseAsync(request.Id, "test-claimer", CancellationToken.None));

        CosemWork again = Assert.Single(await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None));
        Assert.Equal(request.Id, again.Id);
    }

    [Fact]
    public async Task Complete_writes_the_result_and_notifies()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);

        string heard = await HearAsync(
            "dc_cosem_result",
            request.Id.ToString(),
            async () => Assert.True(await queue.CompleteAsync(
                request.Id, "test-claimer", succeeded: false, "UndefinedObject", resultXml: null, error: null, DateTime.UtcNow, CancellationToken.None)));

        Assert.Equal(request.Id.ToString(), heard);
        Assert.Equal("failed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Equal("UndefinedObject", await ScalarAsync($"SELECT result_code FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.NotNull(await ScalarAsync($"SELECT completed_at_utc::text FROM dc.cosem_request WHERE id = '{request.Id}';"));
    }

    // The task runner expired the row first: the Connector's late answer is ignored.
    [Fact]
    public async Task Complete_after_expiry_changes_nothing()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);
        await ExecuteAsync($"UPDATE dc.cosem_request SET status = 'expired', error = 'expired' WHERE id = '{request.Id}';");

        bool completed = await queue.CompleteAsync(
            request.Id, "test-claimer", succeeded: true, resultCode: null, "<OctetString Value=\"00\" />", error: null, DateTime.UtcNow, CancellationToken.None);

        Assert.False(completed);
        Assert.Equal("expired", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.Null(await ScalarAsync($"SELECT result_xml FROM dc.cosem_request WHERE id = '{request.Id}';"));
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
        await ExecuteAsync($"UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{stale.Id}';");

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);

        Assert.Empty(claimed);
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{stale.Id}';"));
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

        await ExecuteAsync($"UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{orphan.Id}';");

        IReadOnlyList<CosemWork> claimed = await queue.ClaimAsync([cancelledName, orphanName], [], "test-claimer", 32, CancellationToken.None);

        Assert.Empty(claimed);
        Assert.Equal("cancelled", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{cancelled.Id}';"));
        Assert.Equal("pending", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{orphan.Id}';"));
    }

    // M-1: after the meter's lock is taken, the send starts only while the row is still claimed by this worker; starting
    // restamps the claim, so the silence clock counts from the real start of the send.
    [Fact]
    public async Task Start_needs_the_row_still_claimed_by_this_claimer_and_restamps_the_claim()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);
        await ExecuteAsync($"UPDATE dc.cosem_request SET claimed_at_utc = now() - interval '1 minute' WHERE id = '{request.Id}';");

        Assert.False(await queue.StartAsync(request.Id, "other-claimer", CancellationToken.None));
        Assert.True(await queue.StartAsync(request.Id, "test-claimer", CancellationToken.None));
        Assert.Equal(
            "true",
            await ScalarAsync($"SELECT (claimed_at_utc > now() - interval '30 seconds')::text FROM dc.cosem_request WHERE id = '{request.Id}';"));

        await ExecuteAsync($"UPDATE dc.cosem_request SET status = 'failed', error = 'silent' WHERE id = '{request.Id}';");
        Assert.False(await queue.StartAsync(request.Id, "test-claimer", CancellationToken.None));
    }

    // M-2: only the claimer completes or hands back its row.
    [Fact]
    public async Task Complete_and_release_by_another_claimer_change_nothing()
    {
        string name = NewName();
        CosemRequest request = await QueueAsync(name);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);

        Assert.False(await queue.CompleteAsync(request.Id, "other-claimer", true, null, null, null, DateTime.UtcNow, CancellationToken.None));
        Assert.False(await queue.ReleaseAsync(request.Id, "other-claimer", CancellationToken.None));

        Assert.Equal("claimed", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';"));
        Assert.True(await queue.CompleteAsync(request.Id, "test-claimer", true, null, null, null, DateTime.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task Claim_takes_a_meter_behind_a_connected_gateway()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest behind = await QueueBehindAsync(gateway);
        CosemRequest elsewhere = await QueueBehindAsync(await GatewayAsync());

        CosemWork work = Assert.Single(await ClaimAsync([], [new GatewayCapacity(gateway.Name, 3)]));

        Assert.Equal((behind.Id, behind.DeviceProfileId.Value, behind.LogicalDeviceName, gateway.Name),
            (work.Id, work.DeviceProfileId, work.LogicalDeviceName, work.GatewayName));
        Assert.Equal("test-claimer", await ScalarAsync($"SELECT claimed_by FROM dc.cosem_request WHERE id = '{behind.Id}';"));
        Assert.Equal("pending", await StatusAsync(elsewhere));
    }

    [Fact]
    public async Task Claim_never_exceeds_the_free_slots()
    {
        Gateway first = await GatewayAsync();
        Gateway second = await GatewayAsync();
        var requests = new List<CosemRequest>();
        for (int i = 0; i < 4; i++)
        {
            requests.Add(await QueueBehindAsync(first));
        }

        CosemRequest other = await QueueBehindAsync(second);
        string directName = NewName();
        CosemRequest direct = await QueueAsync(directName);

        // The limit of the direct devices is not the gateways'.
        IReadOnlyList<CosemWork> claimed = await ClaimAsync([directName], [new(first.Name, 2), new(second.Name, 5)], max: 1);
        IReadOnlyList<CosemWork> none = await ClaimAsync([directName], [new(first.Name, 0)]);

        Assert.Equal([requests[0].Id, requests[1].Id, other.Id, direct.Id], claimed.Select(w => w.Id));
        Assert.Equal([first.Name, first.Name, second.Name, null], claimed.Select(w => w.GatewayName));
        Assert.Empty(none);
        Assert.Equal("pending", await StatusAsync(requests[2]));
    }

    // Two Connectors that both think the gateway is theirs: each keeps its own limit and no row is shared.
    [Fact]
    public async Task Two_claimers_of_one_gateway_never_share_a_row()
    {
        Gateway gateway = await GatewayAsync();
        for (int i = 0; i < 10; i++)
        {
            await QueueBehindAsync(gateway);
        }

        await using var other = new CosemRequestQueue(
            Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!, CosemTestTimings.Limits.Unclaimed, NullLogger<CosemRequestQueue>.Instance);

        IReadOnlyList<CosemWork>[] claims = await Task.WhenAll(
            Task.Run(() => queue.ClaimAsync([], [new(gateway.Name, 3)], "claimer-a", 32, CancellationToken.None)),
            Task.Run(() => other.ClaimAsync([], [new(gateway.Name, 3)], "claimer-b", 32, CancellationToken.None)));

        Assert.All(claims, claimed => Assert.Equal(3, claimed.Count));
        Assert.Empty(claims[0].Select(w => w.Id).Intersect(claims[1].Select(w => w.Id)));
        Assert.Equal(
            (claims[0].Count + claims[1].Count).ToString(System.Globalization.CultureInfo.InvariantCulture),
            await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_request WHERE status = 'claimed' AND claimed_by IN ('claimer-a', 'claimer-b') AND device_profile_id IN (SELECT id FROM dc.device_profile WHERE gateway_device_id = '{gateway.Device}');"));
    }

    [Fact]
    public async Task Gateways_own_request_takes_a_slot()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest own = await QueueAsync(gateway.Name, new DeviceProfileId(gateway.Profile), 8, "0-0:1.0.0.255", 2);
        CosemRequest behind = await QueueBehindAsync(gateway);

        CosemWork work = Assert.Single(await ClaimAsync([], [new(gateway.Name, 1)]));

        Assert.Equal((own.Id, gateway.Name, gateway.Name), (work.Id, work.LogicalDeviceName, work.GatewayName));
        Assert.Equal("pending", await StatusAsync(behind));
    }

    // It still has the connection it dialled in on, so the Connector lists its name.
    [Fact]
    public async Task Registered_meter_is_not_claimed_by_its_own_socket()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest request = await QueueBehindAsync(gateway);

        Assert.Empty(await ClaimAsync([request.LogicalDeviceName], []));
        Assert.Equal("pending", await StatusAsync(request));

        CosemWork work = Assert.Single(await ClaimAsync([request.LogicalDeviceName], [new(gateway.Name, 1)]));
        Assert.Equal(gateway.Name, work.GatewayName);
    }

    [Fact]
    public async Task Unregistered_meter_is_claimed_directly_again()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest request = await QueueBehindAsync(gateway);

        await CosemTestProfiles.SetGatewayAsync(request.DeviceProfileId.Value, null);

        Assert.Empty(await ClaimAsync([], [new(gateway.Name, 1)]));
        CosemWork work = Assert.Single(await ClaimAsync([request.LogicalDeviceName], [new(gateway.Name, 1)]));
        Assert.Null(work.GatewayName);
    }

    // It waits for a slot of a gateway that is here: queued long ago, seen just now.
    [Fact]
    public async Task Touch_keeps_a_waiting_request_claimable()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest behind = await QueueBehindAsync(gateway);
        CosemRequest own = await QueueAsync(gateway.Name, new DeviceProfileId(gateway.Profile), 8, "0-0:1.0.0.255", 2);

        await queue.TouchAsync([gateway.Name], [], "test-claimer", CancellationToken.None);
        await ExecuteAsync($"UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id IN ('{behind.Id}', '{own.Id}');");

        Assert.True(await SeenAsync(behind));
        Assert.True(await SeenAsync(own));
        Assert.Equal(2, (await ClaimAsync([], [new(gateway.Name, 2)])).Count);
    }

    // Hours after its task gave up on it, or once it is finished, a request must not come back to life.
    [Fact]
    public async Task Touch_leaves_every_other_request_alone()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest stale = await QueueBehindAsync(gateway);
        CosemRequest finished = await QueueBehindAsync(gateway);
        CosemRequest otherGateways = await QueueBehindAsync(await GatewayAsync());
        CosemRequest direct = await QueueAsync(NewName());
        CosemRequest foreign = await QueueBehindAsync(gateway);
        await ExecuteAsync(
            $"""
            UPDATE dc.cosem_request SET requested_at_utc = now() - interval '1 hour' WHERE id = '{stale.Id}';
            UPDATE dc.cosem_request SET status = 'failed', claimed_by = 'test-claimer' WHERE id = '{finished.Id}';
            UPDATE dc.cosem_request SET status = 'claimed', claimed_by = 'other-claimer', claimed_at_utc = now() WHERE id = '{foreign.Id}';
            """);

        await queue.TouchAsync([gateway.Name], [finished.Id, foreign.Id], "test-claimer", CancellationToken.None);

        foreach (CosemRequest untouched in new[] { stale, finished, otherGateways, direct, foreign })
        {
            Assert.False(await SeenAsync(untouched));
        }

        Assert.Equal("failed", await StatusAsync(finished));
        Assert.DoesNotContain(await ClaimAsync([], [new(gateway.Name, 9)]), work => work.Id == stale.Id);
    }

    [Fact]
    public async Task Touch_marks_the_claimers_requests_in_flight()
    {
        Gateway gateway = await GatewayAsync();
        CosemRequest running = await QueueBehindAsync(gateway);
        CosemRequest notNamed = await QueueBehindAsync(gateway);
        Assert.Equal(2, (await ClaimAsync([], [new(gateway.Name, 2)])).Count);

        await queue.TouchAsync([], [running.Id], "test-claimer", CancellationToken.None);

        Assert.True(await SeenAsync(running));
        Assert.False(await SeenAsync(notNamed));
        Assert.Equal("claimed", await StatusAsync(running));
    }

    private sealed record Gateway(Guid Profile, Guid Device, string Name);

    private async Task<Gateway> GatewayAsync()
    {
        var profile = Guid.CreateVersion7();
        string name = NewName();

        return new Gateway(profile, await profiles.InsertAsync(profile, name), name);
    }

    /// <summary>A request of a new meter under <paramref name="gateway"/>.</summary>
    private async Task<CosemRequest> QueueBehindAsync(Gateway gateway)
    {
        var profile = new DeviceProfileId(Guid.CreateVersion7());
        string name = NewName();
        await profiles.InsertAsync(profile.Value, name, gateway.Device);

        return await QueueAsync(name, profile, 8, "0-0:1.0.0.255", 2);
    }

    private Task<IReadOnlyList<CosemWork>> ClaimAsync(string[] directNames, GatewayCapacity[] gateways, int max = 32)
        => queue.ClaimAsync(directNames, gateways, "test-claimer", max, CancellationToken.None);

    private Task<string?> StatusAsync(CosemRequest request) => ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{request.Id}';");

    private async Task<bool> SeenAsync(CosemRequest request)
        => await ScalarAsync($"SELECT (last_seen_at_utc > now() - interval '1 minute')::text FROM dc.cosem_request WHERE id = '{request.Id}';") == "true";

    private const string AssociationObis = "0-0:40.0.0.255";

    private const string TwoObjects = """
        <Array Qty="02"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
        <Structure Qty="02"><Array Qty="02"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure>
        <Structure Qty="02"><Int8 Value="02" /><Enum Value="03" /></Structure></Array><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure></Array></Structure></Structure>
        <Structure Qty="04"><UInt16 Value="0003" /><UInt8 Value="00" /><OctetString Value="0100010800FF" />
        <Structure Qty="02"><Array Qty="01"><Structure Qty="02"><Int8 Value="02" /><Enum Value="01" /></Structure></Array><Array Qty="00" /></Structure></Structure></Array>
        """;

    private const string OneObject = """
        <Array Qty="01"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
        <Structure Qty="02"><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure></Array><Array Qty="00" /></Structure></Structure></Array>
        """;

    // The meter's object_list Get stores what it listed, stamped with the request's completion time.
    [Fact]
    public async Task Completing_object_list_get_stores_objects()
    {
        CosemRequest request = await CompleteObjectListAsync(TwoObjects);

        Assert.Equal("2", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{request.DeviceProfileId.Value}';"));
        Assert.Equal(
            "true",
            await ScalarAsync(
                $"""
                SELECT (count(*) = 2 AND bool_and(o.read_at_utc = r.completed_at_utc))::text
                FROM dc.cosem_object o, dc.cosem_request r
                WHERE o.device_profile_id = '{request.DeviceProfileId.Value}' AND r.id = '{request.Id}';
                """));
        Assert.Equal(
            "[{\"mode\": 1, \"index\": 1}, {\"mode\": 3, \"index\": 2}]",
            await ScalarAsync($"SELECT attribute_access::text FROM dc.cosem_object WHERE device_profile_id = '{request.DeviceProfileId.Value}' AND class_id = 8;"));
    }

    [Fact]
    public async Task New_list_replaces_old_rows()
    {
        CosemRequest first = await CompleteObjectListAsync(TwoObjects);
        CosemRequest second = await CompleteObjectListAsync(OneObject, first.DeviceProfileId);

        Assert.Equal(first.DeviceProfileId, second.DeviceProfileId);
        Assert.Equal("1", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{first.DeviceProfileId.Value}';"));
    }

    [Fact]
    public async Task Dotted_obis_stores_too()
    {
        CosemRequest request = await CompleteObjectListAsync(TwoObjects, obis: "0.0.40.0.0.255");

        Assert.Equal("2", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{request.DeviceProfileId.Value}';"));
    }

    [Fact]
    public async Task Repeated_object_is_stored_once()
    {
        string entry = OneObject["<Array Qty=\"01\">".Length..^"</Array>".Length];
        CosemRequest request = await CompleteObjectListAsync($"<Array Qty=\"02\">{entry}{entry}</Array>");

        Assert.Equal("1", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{request.DeviceProfileId.Value}';"));
    }

    [Fact]
    public async Task Malformed_list_keeps_old_rows_and_succeeds()
    {
        CosemRequest first = await CompleteObjectListAsync(TwoObjects);
        CosemRequest second = await CompleteObjectListAsync("<Array Qty=\"01\"><UInt8 Value=\"00\" /></Array>", first.DeviceProfileId);

        Assert.Equal("succeeded", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{second.Id}';"));
        Assert.Equal("2", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{first.DeviceProfileId.Value}';"));
    }

    [Fact]
    public async Task Empty_list_clears_rows()
    {
        CosemRequest first = await CompleteObjectListAsync(TwoObjects);
        CosemRequest second = await CompleteObjectListAsync("<Array Qty=\"00\" />", first.DeviceProfileId);

        Assert.Equal("0", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{first.DeviceProfileId.Value}';"));
        Assert.Equal("succeeded", await ScalarAsync($"SELECT status FROM dc.cosem_request WHERE id = '{second.Id}';"));
    }

    [Fact]
    public async Task Failed_object_list_get_keeps_rows()
    {
        CosemRequest first = await CompleteObjectListAsync(TwoObjects);
        await CompleteObjectListAsync(TwoObjects, first.DeviceProfileId, succeeded: false);
        await CompleteObjectListAsync(OneObject, first.DeviceProfileId, classId: 8, obis: "0-0:1.0.0.255", index: 2);

        Assert.Equal("2", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id = '{first.DeviceProfileId.Value}';"));
    }

    [Fact]
    public async Task Other_gets_store_nothing()
    {
        CosemRequest other = await CompleteObjectListAsync(TwoObjects, classId: 8, obis: "0-0:1.0.0.255", index: 2);
        CosemRequest failed = await CompleteObjectListAsync(TwoObjects, succeeded: false);

        Assert.Equal("0", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_object WHERE device_profile_id IN ('{other.DeviceProfileId.Value}', '{failed.DeviceProfileId.Value}');"));
    }

    // Queues a Get, claims and completes it through the queue under test.
    private async Task<CosemRequest> CompleteObjectListAsync(
        string resultXml, DeviceProfileId? profile = null, bool succeeded = true, ushort classId = 15, string obis = AssociationObis, byte index = 2)
    {
        string name = NewName();
        if (profile is not null)
        {
            // The first call named the profile; this one's meter goes by the same name.
            name = (await ScalarAsync($"SELECT logical_device_name FROM dc.device_profile WHERE id = '{profile.Value}';"))!;
        }

        CosemRequest request = await QueueAsync(name, profile, classId, obis, index);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);

        Assert.True(await queue.CompleteAsync(request.Id, "test-claimer", succeeded, null, resultXml, null, DateTime.UtcNow, CancellationToken.None));
        return request;
    }

    public async ValueTask DisposeAsync()
    {
        await queue.DisposeAsync();
        await profiles.DisposeAsync();
    }

    private static string NewName() => "Q" + Guid.CreateVersion7().ToString("N")[^15..];

    private Task<CosemRequest> QueueAsync(string logicalDeviceName) => QueueAsync(logicalDeviceName, null, 8, "0-0:1.0.0.255", 2);

    private async Task<CosemRequest> QueueAsync(
        string logicalDeviceName, DeviceProfileId? profile, ushort classId, string obis, byte index, byte? accessSelector = null, string? accessXml = null)
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        if (profile is null)
        {
            profile = new DeviceProfileId(Guid.CreateVersion7());
            await profiles.InsertAsync(profile.Value, logicalDeviceName);
        }

        var request = CosemRequest.Queue(
            profile, Guid.CreateVersion7(), logicalDeviceName, Guid.CreateVersion7(), itemId,
            CosemOperation.Get, classId, obis, index, "clock.time.get", null, Guid.CreateVersion7(), DateTime.UtcNow, accessSelector, accessXml);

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
