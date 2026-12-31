using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using static Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>
/// The Connector reads the meters behind a simulated gateway (DCU) by itself: when the gateway has been read, and at each check
/// after that, in the slots the operator's requests leave free. The worker looks at least every 5 seconds whether a check is due.
/// </summary>
public class GatewayMeterReadTests
{
    private const uint FirstMeter = 10_001_001;

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan settle = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan longAgo = TimeSpan.FromHours(25);
    private static readonly string gateway = ConnectorAndFleet.GatewayNameOf(1);

    [Fact]
    public async Task Gateway_connects_and_its_meters_are_read()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 5);

        await WaitUntilAsync(() => system.Profiles.Firmwares.Count == 6);

        DeviceReading[] readings = [.. system.OnlineDevices.LastReadings.Where(r => r.LogicalDeviceName != gateway).OrderBy(r => r.LogicalDeviceName, StringComparer.Ordinal)];
        Assert.Equal(Enumerable.Range(0, 5).Select(Meter), readings.Select(r => r.LogicalDeviceName));
        Assert.Equal(Enumerable.Range(1, 5).Select(i => $"1000100{i}"), readings.Select(r => r.SerialNumber));
        Assert.All(readings, r => Assert.InRange(r.MeterClock, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.All(readings, r => Assert.NotNull(r.EnergyWh));
        Assert.All(system.Profiles.Firmwares, f => Assert.Equal("1.0.0", f.Raw));
        Assert.Equal(6, system.Profiles.Firmwares.Select(f => f.ProfileId).Distinct().Count());
        Assert.Equal(6, system.Profiles.Reads.Count);
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal(1, system.AssociationsOf(0).MostOpen);
    }

    [Fact]
    public async Task Recently_read_meter_is_skipped()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        Register(system, 0, TimeSpan.FromHours(23));
        Register(system, 1, longAgo);
        await system.AddGatewayAsync(2, metersRead: false);

        await WaitUntilAsync(() => ReadsOf(system, 1) == 1);
        await WaitForFreeSlotAsync(system);

        Assert.Equal((0, 0), (ReadsOf(system, 0), system.Profiles.LookupsOf(Meter(0))));
    }

    [Fact]
    public async Task Operator_request_goes_before_waiting_reads()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 5, delayMilliseconds: 300);
        await WaitUntilAsync(() => system.AssociationsOf(0).Open.Count == 1);
        int before = system.Profiles.Reads.Count;

        RowState row = await system.Requests.WaitForFinalAsync(AddRequest(system, 4), wait);

        Assert.Equal(Status.Succeeded, row.Status);
        Assert.InRange(system.Profiles.Reads.Count, before, before + 1);
        await WaitUntilAsync(() => system.Profiles.Reads.Count == 6);
        Assert.Equal(1, system.AssociationsOf(0).MostOpen);
    }

    // It costs its response timeout once a day, whatever the number of checks. A new connection is a new chance.
    [Fact]
    public async Task Failed_meter_is_skipped_by_the_next_checks_on_the_same_connection()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften());
        Register(system, 0, longAgo);
        Register(system, 1, longAgo);
        await system.AddGatewayAsync(2, new() { ["Gateways:SilentMeters"] = "1" }, metersRead: false);
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));

        await WaitUntilAsync(() => ReadsOf(system, 1) == 1);
        int checks = system.Profiles.Checks;
        await WaitUntilAsync(() => system.Profiles.Checks >= checks + 2);

        Assert.Equal(1, system.Profiles.LookupsOf(Meter(0)));
        Assert.Equal(Meter(0), Assert.Single(system.OnlineDevices.Failures).LogicalDeviceName);

        await system.RestartFleetsAsync();
        await WaitUntilAsync(() => system.Profiles.LookupsOf(Meter(0)) == 2);
        Assert.Equal(1, ReadsOf(system, 1));
    }

    // The gateway may stay connected for weeks, and one late answer is enough to fail a read.
    [Fact]
    public async Task Failed_meter_is_tried_again_after_the_read_age_and_not_before()
    {
        var time = new ShiftedTime();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: s => s.AddSingleton<TimeProvider>(time));
        system.Profiles.AddBehindGateway(Meter(0), gateway, SimulatedGateway.AddressOf(FirstMeter));
        await system.AddGatewayAsync(1, new() { ["Gateways:SilentMeters"] = "1" }, metersRead: false);
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        await WaitUntilAsync(() => system.OnlineDevices.Failures.Count == 1);
        await WaitForFreeSlotAsync(system);

        time.Advance(TimeSpan.FromHours(23));
        await WaitUntilAsync(() => system.Profiles.Checks == 2);
        await Task.Delay(settle);
        Assert.Equal(1, system.Profiles.LookupsOf(Meter(0)));

        time.Advance(TimeSpan.FromHours(1));
        await WaitUntilAsync(() => system.Profiles.LookupsOf(Meter(0)) == 2);

        // It failed again, so it waits as long again.
        await WaitForFreeSlotAsync(system);
        time.Advance(TimeSpan.FromHours(23));
        await WaitUntilAsync(() => system.Profiles.Checks == 4);
        await Task.Delay(settle);
        Assert.Equal(2, system.Profiles.LookupsOf(Meter(0)));
    }

    // The gateway drops what is sent to an address it does not have.
    [Fact]
    public async Task New_address_makes_a_failed_meter_due_again()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften());
        await system.AddGatewayAsync(1);
        system.Profiles.AddBehindGateway(Meter(0), gateway, SimulatedGateway.AddressOf(99));
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        system.Profiles.SetLastRead(Meter(0), longAgo);
        await WaitUntilAsync(() => system.OnlineDevices.Failures.Count == 1);

        system.Profiles.AddBehindGateway(Meter(0), gateway, SimulatedGateway.AddressOf(FirstMeter));

        await WaitUntilAsync(() => ReadsOf(system, 0) == 1);
        Assert.Equal(2, system.Profiles.LookupsOf(Meter(0)));
    }

    [Fact]
    public async Task Newly_registered_meter_is_read_at_the_next_check()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften());
        await system.AddGatewayAsync(1, metersReady: false, metersRead: false);
        await WaitUntilAsync(() => system.Profiles.Checks >= 1);

        Register(system, 0, longAgo);

        await WaitUntilAsync(() => ReadsOf(system, 0) == 1);
    }

    // A gateway stays connected for weeks: only a meter that failed is left out, not one that was read.
    [Fact]
    public async Task Read_meter_is_read_again_when_due_on_the_same_connection()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften());
        await system.AddGatewayAsync(1, metersRead: false);
        await WaitUntilAsync(() => ReadsOf(system, 0) == 1);

        system.Profiles.SetLastRead(Meter(0), longAgo);

        await WaitUntilAsync(() => ReadsOf(system, 0) == 2);
    }

    // Whatever keeps it from being stored may keep doing so: it is not repeated at every check.
    [Fact]
    public async Task Read_that_could_not_be_recorded_counts_as_a_failed_one()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften());
        await system.AddGatewayAsync(1);
        await WaitUntilAsync(() => system.Profiles.Firmwares.Count == 1);
        system.Profiles.RecordThrows = true;
        system.Profiles.SetLastRead(Meter(0), longAgo);
        await WaitUntilAsync(() => system.OnlineDevices.Failures.Any(f => f.LogicalDeviceName == Meter(0)));
        await WaitForFreeSlotAsync(system);
        int checks = system.Profiles.Checks;

        system.Profiles.RecordThrows = false;
        await WaitUntilAsync(() => system.Profiles.Checks >= checks + 2);
        await Task.Delay(settle);

        Assert.Equal((1, 0), (system.Profiles.LookupsOf(Meter(0)), ReadsOf(system, 0)));
    }

    // Listed as due, and moved while another meter's read holds the only slot.
    [Fact]
    public async Task Meter_that_moved_since_it_was_listed_is_not_read()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Register(system, 0, longAgo * 2);
        Register(system, 1, longAgo);
        await system.AddGatewayAsync(2, metersRead: false);
        await WaitForTakenSlotAsync(system);

        system.Profiles.AddBehindGateway(Meter(1), ConnectorAndFleet.GatewayNameOf(2), SimulatedGateway.AddressOf(FirstMeter + 1));
        await session.DisposeAsync();

        await WaitUntilAsync(() => system.Profiles.LookupsOf(Meter(1)) == 1);
        await WaitForFreeSlotAsync(system);
        Assert.Equal((1, 0), (ReadsOf(system, 0), ReadsOf(system, 1)));
        Assert.Empty(system.OnlineDevices.Failures);
    }

    // Its read waits for the lock meanwhile. With the address it was listed with, it would fail and use up its attempt.
    [Fact]
    public async Task Address_changed_while_the_read_waits_for_the_meters_lock_is_used()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften());
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        await system.AddGatewayAsync(1);
        system.Profiles.AddBehindGateway(Meter(0), gateway, SimulatedGateway.AddressOf(99));
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        system.Profiles.SetLastRead(Meter(0), longAgo);
        await WaitForTakenSlotAsync(system);

        system.Profiles.AddBehindGateway(Meter(0), gateway, SimulatedGateway.AddressOf(FirstMeter));
        await session.DisposeAsync();

        await WaitUntilAsync(() => ReadsOf(system, 0) == 1);
        Assert.Equal(1, system.Profiles.LookupsOf(Meter(0)));
        Assert.Empty(system.OnlineDevices.Failures);
    }

    // It would only wait for the meter's lock, and keep the slot from another meter's request meanwhile.
    [Fact]
    public async Task Meter_with_a_running_request_takes_no_second_slot()
    {
        var sender = new HangingSender();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(CheckOften(), s => s.AddSingleton<ICosemRequestSender>(sender));
        await system.AddGatewayAsync(2, maxParallel: 2);
        AddRequest(system, 0);
        await WaitUntilAsync(() => sender.Sent.Count == 1);
        int checks = system.Profiles.Checks;
        system.Profiles.SetLastRead(Meter(0), longAgo);
        await WaitUntilAsync(() => system.Profiles.Checks >= checks + 2);

        AddRequest(system, 1);

        await WaitUntilAsync(() => sender.Sent.Count == 2);
        Assert.Equal(0, ReadsOf(system, 0));
    }

    // Whether an operator's request waits is not known then, so no slot is given away.
    [Fact]
    public async Task Nothing_is_read_while_requests_cannot_be_claimed()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Requests.ClaimThrows = true;
        await system.AddGatewayAsync(1, metersRead: false);
        await WaitForFreeSlotAsync(system);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Equal(0, system.Profiles.LookupsOf(Meter(0)));

        system.Requests.ClaimThrows = false;

        await WaitUntilAsync(() => ReadsOf(system, 0) == 1);
    }

    [Fact]
    public async Task Gateway_lost_in_the_middle_of_a_round_starts_a_new_one_when_it_is_back()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 4, delayMilliseconds: 100);
        await WaitUntilAsync(() => system.Profiles.Reads.Count == 3 && system.AssociationsOf(0).Open.Count == 1);

        await system.StopFleetsAsync();
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);
        await Task.Delay(TimeSpan.FromSeconds(1));
        int tried = Enumerable.Range(0, 4).Sum(i => system.Profiles.LookupsOf(Meter(i)));
        await system.RestartFleetsAsync();

        await WaitUntilAsync(() => Enumerable.Range(0, 4).All(i => ReadsOf(system, i) == 1));
        Assert.InRange(tried, 2, 3);
    }

    // The old connection's read still runs when the gateway is back: the meter is not read twice at once, nor right after it.
    [Fact]
    public async Task Redialled_gateway_does_not_read_a_meter_whose_read_still_runs()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Register(system, 0, longAgo * 2);
        Register(system, 1, longAgo);
        await system.AddGatewayAsync(2, metersRead: false);
        await WaitForTakenSlotAsync(system);

        await system.RestartFleetsAsync();

        await WaitUntilAsync(() => ReadsOf(system, 1) == 1);
        await WaitForFreeSlotAsync(system);
        await session.DisposeAsync();
    }

    [Fact]
    public async Task Shutdown_ends_a_running_read_without_a_failure()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 3, delayMilliseconds: 1000);
        await WaitUntilAsync(() => system.AssociationsOf(0).Open.Count == 1);
        var stopping = Stopwatch.StartNew();

        await system.StopConnectorAsync();

        Assert.InRange(stopping.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(4));
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal(1, Enumerable.Range(0, 3).Sum(i => system.Profiles.LookupsOf(Meter(i))));
    }

    // Clock, serial and energy, then firmware: four requests, each with an id of its own from the ones the sender uses too.
    [Fact]
    public async Task Reads_and_requests_of_a_meter_share_its_invoke_ids()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        await WaitUntilAsync(() => system.Profiles.Firmwares.Count == 2);
        await WaitForFreeSlotAsync(system);
        await system.Requests.WaitForFinalAsync(AddRequest(system, 0), wait);

        Assert.Equal("C7", system.InvokeIds.Next(system.Profiles.LinkOf(Meter(0))!.Value.ProfileId));
    }

    // The answers of the read that was given up arrive during the next ones. Those may fail, but never record a wrong value.
    [Fact]
    public async Task Late_answer_is_never_recorded_as_a_reading()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(1, new() { ["Gateways:ResponseDelayMilliseconds"] = "400" });
        await WaitForFreeSlotAsync(system);
        OnlineDevices.OnlineGateway online = Assert.Single(system.OnlineDevices.Gateways);

        Assert.False(await ReadAsync(TimeSpan.FromMilliseconds(150)));
        for (int i = 0; i < 3; i++)
        {
            await ReadAsync(TimeSpan.FromSeconds(5));
        }

        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.True(await ReadAsync(TimeSpan.FromSeconds(5)));
        Assert.All(
            system.Profiles.Reads.Where(r => r.Reading.LogicalDeviceName == Meter(0)),
            r => Assert.Equal("10001001", r.Reading.SerialNumber));

        async Task<bool> ReadAsync(TimeSpan timeout)
        {
            system.Profiles.SetResponseTimeout(Meter(0), timeout);
            DeviceEndpoint? endpoint = await system.Profiles.FindByProfileAsync(system.Profiles.LinkOf(Meter(0))!.Value.ProfileId, CancellationToken.None);
            return await system.MeterReader.ReadAsync(endpoint!, online.Connection, online.ConnectedAtUtc, CancellationToken.None);
        }
    }

    // The meter's answer is genuine but for its invoke id, as a late one's is.
    [Fact]
    public async Task Answer_with_another_invoke_id_is_not_recorded()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await using var proxy = new StaleAnswerProxy(system.Port, new MeterIdentity("SRG", 90, MeterType.SinglePhase, 7, 2026, FirstMeter).SystemTitle);
        await system.AddGatewayAsync(1, new() { ["ConnectorPort"] = $"{proxy.Port}" }, metersRead: false);

        await WaitUntilAsync(() => system.OnlineDevices.Failures.Count == 1);

        Assert.Equal((Meter(0), "The answer belongs to an earlier request."), system.OnlineDevices.Failures.Select(f => (f.LogicalDeviceName, f.Error)).Single());
        Assert.Equal(3, proxy.Changed);
        Assert.Equal(0, ReadsOf(system, 0));
    }

    private static string Meter(int index) => ConnectorAndFleet.NameOf(FirstMeter + (uint)index);

    private static int ReadsOf(ConnectorAndFleet system, int meter)
        => system.Profiles.Reads.Count(r => r.Reading.LogicalDeviceName == Meter(meter));

    private static Guid AddRequest(ConnectorAndFleet system, int meter)
        => system.Requests.Add(Meter(meter), CosemOperation.Get, 1, "0-0:96.1.0.255", 2);

    /// <summary>A Ready meter of the first gateway, last read that long ago.</summary>
    private static void Register(ConnectorAndFleet system, int meter, TimeSpan lastRead)
    {
        system.Profiles.AddBehindGateway(Meter(meter), gateway, SimulatedGateway.AddressOf(FirstMeter + (uint)meter));
        system.Profiles.SetLastRead(Meter(meter), lastRead);
    }

    /// <summary>A check is due every time the worker looks.</summary>
    private static Dictionary<string, string?> CheckOften() => new() { ["Sergin:Connector:GatewayMeterCheckMinutes"] = "0.01" };

    /// <summary>One gateway with a limit of 1, and meters that were never read.</summary>
    private static async Task<ConnectorAndFleet> StartAsync(int meters, int delayMilliseconds = 0)
    {
        ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(
            meters, new() { ["Gateways:ResponseDelayMilliseconds"] = $"{delayMilliseconds}" }, metersRead: false);
        return system;
    }

    private static Task WaitForFreeSlotAsync(ConnectorAndFleet system)
        => WaitUntilAsync(() => system.OnlineDevices.Gateways.Any(g => g.Slots is { Free: 1 }));

    /// <summary>Until a read holds the only slot, and not just the claim for a moment.</summary>
    private static async Task WaitForTakenSlotAsync(ConnectorAndFleet system)
    {
        DateTimeOffset? since = null;
        await WaitUntilAsync(() =>
        {
            since = system.OnlineDevices.Gateways.Any(g => g.Slots is { Free: 0 }) ? since ?? DateTimeOffset.UtcNow : null;
            return DateTimeOffset.UtcNow - since > settle;
        });
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + wait;
        while (!condition())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, $"Condition not met within {wait}.");
            await Task.Delay(20);
        }
    }

    /// <summary>A sender whose requests never come back.</summary>
    private sealed class HangingSender : ICosemRequestSender
    {
        private readonly ConcurrentQueue<CosemWork> sent = new();

        public IReadOnlyCollection<CosemWork> Sent => [.. sent];

        public async Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
        {
            sent.Enqueue(work);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new CosemSendResult(true, null, null, null);
        }
    }
}
