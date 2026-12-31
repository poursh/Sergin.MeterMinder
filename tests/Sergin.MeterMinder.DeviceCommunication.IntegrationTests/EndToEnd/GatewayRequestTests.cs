using System.Collections.Concurrent;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using static Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>
/// The COSEM request worker against simulated gateways (DCUs): a meter's request goes through its gateway's connection, within the
/// gateway's limit, and what goes wrong with one meter or one gateway stays there.
/// </summary>
public class GatewayRequestTests
{
    private const string Clock = "0-0:1.0.0.255";
    private const string SerialNumber = "0-0:96.1.0.255";
    private const string Disconnector = "0-0:96.3.10.255";
    private const uint FirstMeter = 10_001_001;

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(30);
    private static readonly string gateway = ConnectorAndFleet.GatewayNameOf(1);

    [Fact]
    public async Task Read_write_and_action_reach_the_right_meter()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2, maxParallel: 2);

        RowState[] serials = await ResultAsync(system, [Serial(system, 0), Serial(system, 1)]);
        RowState zone = await ResultAsync(system, system.Requests.Add(Meter(1), CosemOperation.Set, 8, Clock, 3, """<Int16 Value="FF2E" />"""));
        RowState off = await ResultAsync(system, system.Requests.Add(Meter(0), CosemOperation.Action, 70, Disconnector, 1, CosemData.Integer(0)));
        RowState[] zones = await ResultAsync(
            system, [system.Requests.Add(Meter(0), CosemOperation.Get, 8, Clock, 3), system.Requests.Add(Meter(1), CosemOperation.Get, 8, Clock, 3)]);
        RowState[] outputs = await ResultAsync(
            system,
            [system.Requests.Add(Meter(0), CosemOperation.Get, 70, Disconnector, 2), system.Requests.Add(Meter(1), CosemOperation.Get, 70, Disconnector, 2)]);

        Assert.All([.. serials, zone, off, .. zones, .. outputs], AssertSucceeded);
        Assert.Equal(["10001001", "10001002"], serials.Select(SerialOf));
        Assert.NotEqual("FF2E", ValueOf(zones[0]));
        Assert.Equal("FF2E", ValueOf(zones[1]));
        Assert.Equal(["false", "true"], outputs.Select(ValueOf));
    }

    // The answer of an object list comes in blocks, each of them with the gateway's prefix. The simulated meter does not answer a
    // request for the next block that carries another invoke id than the Get.
    [Fact]
    public async Task Answer_in_blocks_is_joined()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);

        RowState row = await ResultAsync(system, system.Requests.Add(Meter(0), CosemOperation.Get, 15, "0-0:40.0.0.255", 2));

        AssertSucceeded(row);
        Assert.True(CosemObjectListParser.Parse(row.ResultXml!).Value.Count >= 11);
    }

    [Fact]
    public async Task Gateways_own_request_goes_to_the_gateway()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);

        RowState row = await ResultAsync(system, system.Requests.Add(gateway, CosemOperation.Get, 1, SerialNumber, 2));

        AssertSucceeded(row);
        Assert.Equal("00000001", SerialOf(row));
        Assert.Empty(system.AssociationsOf(0).Closed);
    }

    [Fact]
    public async Task Limit_1_never_overlaps()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 4, new() { ["Gateways:ResponseDelayMilliseconds"] = "20" });

        RowState[] rows = await ResultAsync(system, [.. Enumerable.Range(0, 4).Select(i => Serial(system, i))]);

        Assert.All(rows, AssertSucceeded);
        Assert.Equal(["10001001", "10001002", "10001003", "10001004"], rows.Select(SerialOf));
        IReadOnlyList<GatewayAssociations.Interval> held = system.AssociationsOf(0).Closed;
        Assert.Equal(4, held.Select(i => i.Meter).Distinct().Count());
        Assert.Equal(1, system.AssociationsOf(0).MostOpen);
        Assert.All(held.OrderBy(i => i.From).Zip(held.OrderBy(i => i.From).Skip(1)), pair => Assert.True(pair.First.To <= pair.Second.From));
    }

    [Fact]
    public async Task Limit_3_overlaps_and_answers_match()
    {
        await using ConnectorAndFleet system = await StartAsync(
            meters: 8, new() { ["Gateways:ResponseDelayMilliseconds"] = "50" }, maxParallel: 3);

        RowState[] rows = await ResultAsync(system, [.. Enumerable.Range(0, 8).Select(i => Serial(system, i))]);

        Assert.All(rows, AssertSucceeded);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => $"1000100{i + 1}"), rows.Select(SerialOf));
        Assert.Equal(3, system.AssociationsOf(0).MostOpen);
    }

    // Its request fails at its own timeout and gives the only slot back; the socket and the meter after it are not touched.
    [Fact]
    public async Task Silent_meter_fails_alone()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2, new() { ["Gateways:SilentMeters"] = "1" });
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        Guid before = ConnectionOf(system);

        RowState[] rows = await ResultAsync(system, [Serial(system, 0), Serial(system, 1)]);

        Assert.Equal((Status.Failed, 1), (rows[0].Status, rows[0].Claims));
        Assert.Null(rows[0].ResultCode);
        Assert.Equal(DeviceProfileTexts.MeterTimedOut.Default, rows[0].Error);
        AssertSucceeded(rows[1]);
        Assert.Equal("10001002", SerialOf(rows[1]));
        Assert.Equal(before, ConnectionOf(system));
    }

    // A silent meter keeps its gateway's only slot for its whole timeout: nobody else waits for it.
    [Fact]
    public async Task Silent_gateway_holds_up_neither_a_direct_meter_nor_another_gateway()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1, new() { ["Gateways:SilentMeters"] = "1" });
        await system.AddGatewayAsync(1);
        await system.AddFleetAsync(1, stateName: "direct");
        await WaitForSlotsAsync(system, ConnectorAndFleet.GatewayNameOf(2));
        await system.WaitForAsync(online => online.LastReadings.Any(r => r.LogicalDeviceName == ConnectorAndFleet.NameOf(10_000_001)), wait);
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromSeconds(20));
        Guid stuck = Serial(system, 0);
        await system.Requests.WaitForAsync(stuck, status => status == Status.Claimed, wait);

        RowState[] rows = await ResultAsync(
            system,
            [
                system.Requests.Add(ConnectorAndFleet.NameOf(10_001_101), CosemOperation.Get, 1, SerialNumber, 2),
                system.Requests.Add(ConnectorAndFleet.NameOf(10_000_001), CosemOperation.Get, 1, SerialNumber, 2),
            ]);

        Assert.All(rows, AssertSucceeded);
        Assert.Equal(["10001101", "10000001"], rows.Select(SerialOf));
        Assert.Equal(Status.Claimed, system.Requests.Get(stuck).Status);
    }

    // The first meter answers after its request was given up, while the second one's association runs on the same socket.
    [Fact]
    public async Task Late_answer_does_not_reach_the_next_meter()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2, new() { ["Gateways:ResponseDelayMilliseconds"] = "400" });
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(150));

        RowState[] rows = await ResultAsync(system, [Serial(system, 0), Serial(system, 1)]);

        Assert.Equal(Status.Failed, rows[0].Status);
        AssertSucceeded(rows[1]);
        Assert.Equal("10001002", SerialOf(rows[1]));
    }

    // The next request to the same meter meets the late answer in its association. It may fail for it, but never take it for its own.
    // Its own answers are then late too, so requests sent back to back keep failing. Once the meter is quiet they succeed again.
    [Fact]
    public async Task Late_answer_of_the_same_meter_is_never_the_next_requests_result()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1, new() { ["Gateways:ResponseDelayMilliseconds"] = "400" });
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(150));
        RowState late = await ResultAsync(system, system.Requests.Add(Meter(0), CosemOperation.Get, 8, Clock, 2));
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromSeconds(5));

        RowState next = await ResultAsync(system, Serial(system, 0));
        RowState backToBack = await ResultAsync(system, Serial(system, 0));

        // Longer than the meter needs for what is still on its way; the answers nobody waits for are dropped.
        await Task.Delay(TimeSpan.FromSeconds(2));
        RowState last = await ResultAsync(system, Serial(system, 0));

        Assert.Equal(Status.Failed, late.Status);
        Assert.All([next, backToBack], row => Assert.True(row.Status == Status.Failed || SerialOf(row) == "10001001", row.ResultXml));
        Assert.Equal(DeviceProfileTexts.AnswerUnreadable.Default, backToBack.Error);
        Assert.DoesNotContain("Object reference", next.Error ?? string.Empty, StringComparison.Ordinal);
        AssertSucceeded(last);
        Assert.Equal("10001001", SerialOf(last));
    }

    public enum Change
    {
        ToAnotherGateway,
        ToNoGateway,
        GatewayRemoved,
        AddressCleared,
    }

    // The worker is held between its claim and its send. Nothing is sent, and the slot goes back: the next request gets it.
    [Theory]
    [InlineData(Change.ToAnotherGateway, "The meter's gateway or address changed. Send the request again.")]
    [InlineData(Change.ToNoGateway, "The meter's gateway or address changed. Send the request again.")]
    [InlineData(Change.GatewayRemoved, "The gateway of this meter was removed or is not set up in Device Communication.")]
    [InlineData(Change.AddressCleared, "The meter is not ready.")]
    public async Task Link_changed_after_the_claim_fails_the_request(Change change, string error)
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2);
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Guid id = system.Requests.Add(Meter(0), CosemOperation.Action, 70, Disconnector, 1, CosemData.Integer(0));
        await system.Requests.WaitForAsync(id, status => status == Status.Claimed, wait);

        byte[] address = SimulatedGateway.AddressOf(FirstMeter);
        _ = change switch
        {
            Change.ToAnotherGateway => system.Profiles.AddBehindGateway(Meter(0), ConnectorAndFleet.GatewayNameOf(2), address),
            Change.ToNoGateway => system.Profiles.AddReady(Meter(0)),
            Change.GatewayRemoved => system.Profiles.AddBehindGateway(Meter(0), string.Empty, address),
            _ => system.Profiles.AddBehindGateway(Meter(0), gateway, address, ready: false),
        };
        await session.DisposeAsync();

        RowState row = await system.Requests.WaitForFinalAsync(id, wait);
        Assert.Equal((Status.Failed, error, 1), (row.Status, row.Error, row.Claims));
        Assert.Equal(0, system.Requests.Releases);
        Assert.Empty(system.AssociationsOf(0).Closed);
        Assert.Empty(system.AssociationsOf(0).Open);
        AssertSucceeded(await ResultAsync(system, Serial(system, 1)));
    }

    // The stored error is shown to people: a declared text, never the database's own message.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Link_that_cannot_be_read_fails_the_request_as_not_sent(bool behindGateway)
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        string name = behindGateway ? Meter(0) : gateway;
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(name, CancellationToken.None);
        Guid id = system.Requests.Add(name, CosemOperation.Get, 1, SerialNumber, 2);
        await system.Requests.WaitForAsync(id, status => status == Status.Claimed, wait);

        system.Profiles.LinkThrows = true;
        await session.DisposeAsync();

        RowState row = await system.Requests.WaitForFinalAsync(id, wait);
        Assert.Equal((Status.Failed, DeviceProfileTexts.RequestNotSent.Default), (row.Status, row.Error));
    }

    // The meter still has the socket it dialled in on when it is registered. Its requests go through its gateway all the same.
    [Fact]
    public async Task Meter_registered_while_connected_is_reached_through_its_gateway()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, FirstMeter, stateName: "direct");
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
        await system.AddGatewayAsync(1);
        await WaitForSlotsAsync(system, gateway);
        Assert.True(system.OnlineDevices.TryGetConnected(Meter(0), out _, out _));

        RowState row = await ResultAsync(system, Serial(system, 0));

        AssertSucceeded(row);
        Assert.Equal(Meter(0), Assert.Single(system.AssociationsOf(1).Closed.Select(i => i.Meter).Distinct()));
    }

    // Claimed for its own socket, and registered before the send: it is not sent on that socket any more.
    [Fact]
    public async Task Meter_registered_between_its_claim_and_its_send_is_not_sent_to()
    {
        var sender = new HangingSender();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: s => s.AddSingleton<ICosemRequestSender>(sender));
        await system.AddFleetAsync(1, FirstMeter);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Guid id = Serial(system, 0);
        await system.Requests.WaitForAsync(id, status => status == Status.Claimed, wait);

        system.Profiles.AddBehindGateway(Meter(0), gateway, SimulatedGateway.AddressOf(FirstMeter), ready: false);
        await session.DisposeAsync();

        RowState row = await system.Requests.WaitForFinalAsync(id, wait);
        Assert.Equal((Status.Failed, DeviceProfileTexts.GatewayLinkChanged.Default), (row.Status, row.Error));
        Assert.Empty(sender.Sent);
    }

    // The old connection's only slot is never given back here; the new connection has one of its own.
    [Fact]
    public async Task Redialled_gateway_gets_fresh_slots()
    {
        var sender = new HangingSender();
        await using ConnectorAndFleet system = await StartAsync(meters: 3, configure: s => s.AddSingleton<ICosemRequestSender>(sender));
        Serial(system, 0);
        await sender.WaitAsync(1);
        Guid old = ConnectionOf(system);
        Guid second = Serial(system, 1);

        await system.RestartFleetsAsync();
        await sender.WaitAsync(2);
        Serial(system, 2);
        await Task.Delay(TimeSpan.FromSeconds(6));

        Assert.Equal(2, sender.Sent.Count);
        (Guid used, CosemWork work) = sender.Sent.Last();
        Assert.Equal(second, work.Id);
        Assert.NotEqual(old, used);
        Assert.Equal(ConnectionOf(system), used);
    }

    [Fact]
    public async Task Gateway_lost_before_the_send_releases()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Guid id = Serial(system, 0);
        await system.Requests.WaitForAsync(id, status => status == Status.Claimed, wait);

        await system.StopFleetsAsync();
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);
        await session.DisposeAsync();
        await system.Requests.WaitForAsync(id, status => status == Status.Pending, wait);

        Assert.Equal((1, 1), (system.Requests.Releases, system.Requests.Get(id).Claims));

        await system.RestartFleetsAsync();
        AssertSucceeded(await system.Requests.WaitForFinalAsync(id, wait));
    }

    // Held back while the gateway redials: the slot it took is the old connection's, so it never goes out on the new one with it.
    [Fact]
    public async Task Request_claimed_for_an_old_connection_is_released_when_the_gateway_redialled()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Guid id = Serial(system, 0);
        await system.Requests.WaitForAsync(id, status => status == Status.Claimed, wait);

        await system.RestartFleetsAsync();
        await WaitForSlotsAsync(system, gateway);
        await session.DisposeAsync();

        RowState row = await system.Requests.WaitForFinalAsync(id, wait);
        AssertSucceeded(row);
        Assert.Equal((1, 2), (system.Requests.Releases, row.Claims));
    }

    // The meter may have carried it out, so it is failed and stays failed when the gateway is back.
    [Fact]
    public async Task Gateway_lost_during_the_send_fails_once()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1, new() { ["Gateways:ResponseDelayMilliseconds"] = "300" });
        Guid id = system.Requests.Add(Meter(0), CosemOperation.Action, 70, Disconnector, 1, CosemData.Integer(0));
        GatewayAssociations associations = system.AssociationsOf(0);
        await WaitUntilAsync(() => associations.Open.Count == 1);

        await system.StopFleetsAsync();
        RowState failed = await system.Requests.WaitForFinalAsync(id, wait);
        await system.RestartFleetsAsync();
        await WaitForSlotsAsync(system, gateway);
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(Status.Failed, failed.Status);
        Assert.NotNull(failed.Error);
        Assert.Equal(failed, system.Requests.Get(id));
        Assert.Equal((0, 1), (system.Requests.Releases, failed.Claims));
        Assert.Empty(system.AssociationsOf(0).Open);
    }

    // The error is stored on the request and shown to a reader who may not see the gateway.
    [Fact]
    public async Task Closed_gateway_is_not_named_in_the_error()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        DeviceConnection connection = system.OnlineDevices.Gateways.Single().Connection;
        DeviceEndpoint? meter = await system.Profiles.FindByProfileAsync(system.Profiles.LinkOf(Meter(0))!.Value.ProfileId, CancellationToken.None);
        Assert.NotNull(meter);
        var work = new CosemWork(Guid.CreateVersion7(), meter.ProfileId, Meter(0), CosemOperation.Get, 1, SerialNumber, 2, null, GatewayName: gateway);
        await system.StopFleetsAsync();
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);

        IOException error = await Assert.ThrowsAsync<IOException>(() => system.Sender.SendAsync(connection, work, meter, CancellationToken.None));

        Assert.DoesNotContain(gateway, error.Message, StringComparison.Ordinal);
    }

    // One cannot be built, the other not encoded: neither left, so the error must not say that the meter may have acted.
    [Theory]
    [InlineData("<Nonsense />")]
    [InlineData("<UInt8 Value=\"ZZ\" />")]
    public async Task Request_that_cannot_be_prepared_is_reported_as_not_sent(string value)
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);

        RowState bad = await ResultAsync(system, system.Requests.Add(Meter(0), CosemOperation.Set, 8, Clock, 3, value));
        RowState next = await ResultAsync(system, Serial(system, 0));

        Assert.Equal((Status.Failed, DeviceProfileTexts.RequestNotSent.Default), (bad.Status, bad.Error));
        AssertSucceeded(next);
    }

    // Queued while the gateway is still read: its first request must not wait for the worker's next poll.
    [Fact]
    public async Task Request_is_claimed_as_soon_as_the_gateway_has_been_read()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        IAsyncDisposable reading = await system.MeterSessions.EnterAsync(gateway, CancellationToken.None);
        await system.AddGatewayAsync(1);
        await system.WaitForAsync(online => online.Gateways.Count == 1, wait);
        Guid id = Serial(system, 0);

        await reading.DisposeAsync();
        await WaitForSlotsAsync(system, gateway);

        await system.Requests.WaitForAsync(id, status => status != Status.Pending, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Shutdown_during_a_send_fails_the_request_and_hands_back_the_one_that_waits()
    {
        var sender = new HangingSender();
        await using ConnectorAndFleet system = await StartAsync(meters: 2, maxParallel: 2, configure: s => s.AddSingleton<ICosemRequestSender>(sender));
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(1), CancellationToken.None);
        Guid sent = system.Requests.Add(Meter(0), CosemOperation.Set, 8, Clock, 2, CosemData.HesTimeNowMarker);
        Guid waiting = Serial(system, 1);
        await sender.WaitAsync(1);
        await system.Requests.WaitForAsync(waiting, status => status == Status.Claimed, wait);

        await system.StopConnectorAsync();
        await session.DisposeAsync();

        Assert.Equal((Status.Failed, CosemRequestWorker.StoppedInFlight), (system.Requests.Get(sent).Status, system.Requests.Get(sent).Error));
        Assert.Equal(Status.Pending, system.Requests.Get(waiting).Status);
        Assert.Equal(1, system.Requests.Releases);
    }

    // The gateway may stand elsewhere, or speak UTC: the zone is that of the meter's own connection profile.
    [Fact]
    public async Task Meter_gets_the_local_time_of_its_own_zone_not_of_its_gateways()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        system.Profiles.SetClockTimeZone(gateway, "Asia/Tokyo");
        system.Profiles.SetClockTimeZone(Meter(0), "Asia/Tehran");

        Guid set = system.Requests.Add(Meter(0), CosemOperation.Set, 8, Clock, 2, CosemData.HesTimeNowMarker);
        Assert.Equal(Status.Succeeded, (await system.Requests.WaitForFinalAsync(set, wait)).Status);
        RowState read = await system.Requests.WaitForFinalAsync(system.Requests.Add(Meter(0), CosemOperation.Get, 8, Clock, 2), wait);

        CosemDateTime clock = CosemDateTime.FromBytes(Convert.FromHexString(XElement.Parse(read.ResultXml!).Attribute("Value")!.Value)).Value;
        Assert.Null(clock.DeviationMinutes);
        Assert.Equal(210, Math.Round((clock.DateTime - DateTime.UtcNow).TotalMinutes));
    }

    // The task side counts on this: a request that waits for a slot, or is being sent, is not given up while the gateway is here.
    [Fact]
    public async Task Worker_gives_waiting_and_running_requests_a_sign_of_life()
    {
        var sender = new HangingSender();
        await using ConnectorAndFleet system = await StartAsync(meters: 1, configure: s => s.AddSingleton<ICosemRequestSender>(sender));
        Guid id = Serial(system, 0);
        await sender.WaitAsync(1);

        await WaitUntilAsync(() => system.Requests.Touches.Any(t => t.GatewayNames.SequenceEqual([gateway]) && t.InFlight.SequenceEqual([id])));
    }

    private static string Meter(int index) => ConnectorAndFleet.NameOf(FirstMeter + (uint)index);

    private static Guid Serial(ConnectorAndFleet system, int meter)
        => system.Requests.Add(Meter(meter), CosemOperation.Get, 1, SerialNumber, 2);

    private static string ValueOf(RowState row) => XElement.Parse(row.ResultXml!).Attribute("Value")!.Value;

    private static string SerialOf(RowState row) => Encoding.ASCII.GetString(Convert.FromHexString(ValueOf(row)));

    private static void AssertSucceeded(RowState row) => Assert.Equal((Status.Succeeded, null, null), (row.Status, row.ResultCode, row.Error));

    private static async Task<RowState> ResultAsync(ConnectorAndFleet system, Guid id) => await system.Requests.WaitForFinalAsync(id, wait);

    private static Task<RowState[]> ResultAsync(ConnectorAndFleet system, IReadOnlyList<Guid> ids)
        => Task.WhenAll(ids.Select(id => system.Requests.WaitForFinalAsync(id, wait)));

    private static async Task<ConnectorAndFleet> StartAsync(
        int meters, Dictionary<string, string?>? simulator = null, int maxParallel = 1, Action<IServiceCollection>? configure = null)
    {
        ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: configure);
        await system.AddGatewayAsync(meters, simulator, maxParallel);
        await WaitForSlotsAsync(system, gateway);
        return system;
    }

    private static Task WaitForSlotsAsync(ConnectorAndFleet system, string name)
        => system.WaitForAsync(online => online.Gateways.Any(g => g.Name == name && g.Slots is not null), wait);

    private static Guid ConnectionOf(ConnectorAndFleet system)
    {
        Assert.True(system.OnlineDevices.TryGetConnected(gateway, out DeviceConnection? connection, out _));
        return connection.Id;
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

    /// <summary>A sender whose requests never come back: each waits until the Connector stops, whatever happens to its connection.</summary>
    private sealed class HangingSender : ICosemRequestSender
    {
        private readonly ConcurrentQueue<(Guid Connection, CosemWork Work)> sent = new();

        public IReadOnlyCollection<(Guid Connection, CosemWork Work)> Sent => [.. sent];

        public async Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
        {
            sent.Enqueue((connection.Id, work));
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new CosemSendResult(true, null, null, null);
        }

        public Task WaitAsync(int count) => WaitUntilAsync(() => sent.Count >= count);
    }
}
