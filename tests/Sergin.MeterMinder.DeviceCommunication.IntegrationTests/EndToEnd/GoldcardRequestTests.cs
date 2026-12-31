using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using System.Xml.Linq;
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
/// The COSEM request worker against a simulated Goldcard DCU: every request signs in at the DCU with its password, the ones for a
/// meter behind it too, so they go one at a time, and what goes wrong with one of them stays there.
/// </summary>
public class GoldcardRequestTests
{
    private const string Dcu = ConnectorAndFleet.FirstGoldcard;
    private const string Password = "12345678";
    private const string WrongPassword = "not-the-one";
    private const string Clock = "0-0:1.0.0.255";
    private const string UnknownClock = "0-0:1.0.9.255";
    private const string SerialNumber = "0-0:96.1.0.255";
    private const string ObjectList = "0-0:40.0.0.255";

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Read_and_set_the_dcus_clock()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);

        RowState set = await ResultAsync(system, SetClock(system, Clock));
        RowState dcu = await ResultAsync(system, ClockOf(system, Dcu));
        RowState meter = await ResultAsync(system, ClockOf(system, Meter(0)));

        Assert.All([set, dcu, meter], AssertSucceeded);
        Assert.StartsWith("07EF0203", ValueOf(dcu), StringComparison.Ordinal);
        Assert.StartsWith($"{DateTime.UtcNow.Year:X4}", ValueOf(meter), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_and_write_a_meter_behind_it()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2);

        RowState[] serials = await ResultAsync(system, [Serial(system, Meter(0)), Serial(system, Meter(1))]);
        RowState set = await ResultAsync(system, system.Requests.Add(Meter(1), CosemOperation.Set, 8, Clock, 3, """<Int16 Value="FF2E" />"""));
        RowState[] zones = await ResultAsync(system, [.. new[] { Dcu, Meter(0), Meter(1) }.Select(name => system.Requests.Add(name, CosemOperation.Get, 8, Clock, 3))]);

        Assert.All([.. serials, set, .. zones], AssertSucceeded);
        Assert.Equal([Meter(0), Meter(1)], serials.Select(SerialOf));
        Assert.Equal([false, false, true], zones.Select(zone => ValueOf(zone) == "FF2E"));
        Assert.Equal((0, 0), (system.GoldcardOf(0).RefusedRequests, system.GoldcardOf(0).RefusedSignIns));
    }

    // Each block of a meter's answer has the meter's prefix, and those of the DCU have none.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Answer_in_blocks_is_joined(bool ofMeter)
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);

        RowState row = await ResultAsync(system, system.Requests.Add(ofMeter ? Meter(0) : Dcu, CosemOperation.Get, 15, ObjectList, 2));

        AssertSucceeded(row);
        Assert.True(CosemObjectListParser.Parse(row.ResultXml!).Value.Count >= 10);
    }

    // One of each before every answer, so both come while the Connector waits for that answer.
    [Fact]
    public async Task Heartbeat_and_push_during_a_request_do_not_disturb_it()
    {
        await using ConnectorAndFleet system = await StartAsync(
            meters: 1, new() { ["GoldcardGateways:HeartbeatDuringReads"] = "true", ["GoldcardGateways:PushDuringReads"] = "true" });
        GoldcardRecord record = system.GoldcardOf(0);
        (int pushes, int heartbeats) = (record.PushesSent, record.HeartbeatAnswers);

        RowState[] rows = await ResultAsync(system, [Serial(system, Dcu), Serial(system, Meter(0))]);

        Assert.All(rows, AssertSucceeded);
        Assert.Equal([Dcu, Meter(0)], rows.Select(SerialOf));

        // A sign-in, the request and a release, for each of the two.
        Assert.Equal(6, record.PushesSent - pushes);
        Assert.Equal(0, record.Confirmations);
        await system.WaitForAsync(_ => record.HeartbeatAnswers > heartbeats, wait);
    }

    [Fact]
    public async Task Two_waiting_requests_never_overlap()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2, new() { ["GoldcardGateways:ResponseDelayMilliseconds"] = "200" });

        RowState[] rows = await ResultAsync(system, [Serial(system, Dcu), Serial(system, Meter(0)), Serial(system, Meter(1))]);

        Assert.All(rows, AssertSucceeded);
        Assert.Equal([Dcu, Meter(0), Meter(1)], rows.Select(SerialOf));
        Assert.Equal(1, system.GoldcardOf(0).MostRequestsAtOnce);
    }

    // A DCU that restarts, or that got another HES address, may hang up in place of an answer.
    [Fact]
    public async Task Connection_lost_before_the_answer_says_the_device_may_have_acted()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1, new() { ["GoldcardGateways:ResponseDelayMilliseconds"] = "3000" });
        Guid id = system.Requests.Add(Dcu, CosemOperation.Action, 1, "0-0:96.50.0.255", 139, "<None />", standard: "goldcard-dcu");
        await system.Requests.WaitForAsync(id, status => status == Status.Claimed, wait);
        await Task.Delay(1000);

        await system.StopFleetsAsync();

        RowState row = await system.Requests.WaitForFinalAsync(id, wait);
        Assert.Equal((Status.Failed, 1, DeviceProfileTexts.ConnectionLost.Default), (row.Status, row.Claims, row.Error));
    }

    [Fact]
    public async Task Silent_meter_fails_alone()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2, new() { ["GoldcardGateways:SilentMeters"] = "1" });
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        Guid before = ConnectionOf(system);

        RowState[] rows = await ResultAsync(system, [Serial(system, Meter(0)), Serial(system, Meter(1))]);

        Assert.Equal((Status.Failed, 1, DeviceProfileTexts.MeterTimedOut.Default), (rows[0].Status, rows[0].Claims, rows[0].Error));
        AssertSucceeded(rows[1]);
        Assert.Equal(Meter(1), SerialOf(rows[1]));
        Assert.Equal((before, 1), (ConnectionOf(system), system.GoldcardOf(0).Logins));
    }

    // The DCU and its meters share one sign-in, so none may stay open for the next request, which signs in again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Timed_out_request_is_released_before_the_next_sign_in(bool ofTheDcu)
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system);
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        dcu.Received.Clear();

        dcu.HoldNextGet = true;
        RowState late = await ResultAsync(system, ClockOf(system, ofTheDcu ? Dcu : Meter(0)));
        RowState next = await ResultAsync(system, Serial(system, Meter(1)));

        AssertTimedOut(late);
        AssertOwnSerial(next, Meter(1));
        Assert.Equal("60C06260C062", Convert.ToHexString([.. dcu.Received]));
    }

    // The DCU has the late answer, that of the release after it and the one to the next sign-in ready at the same time.
    [Fact]
    public async Task Late_answer_of_a_meter_is_never_the_next_requests_result()
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system);
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromMilliseconds(500));
        dcu.HoldNextGet = true;
        RowState late = await ResultAsync(system, ClockOf(system, Meter(0)));
        system.Profiles.SetResponseTimeout(Meter(0), TimeSpan.FromSeconds(5));

        RowState next = await ResultAsync(system, Serial(system, Meter(0)));

        AssertTimedOut(late);
        AssertOwnSerial(next, Meter(0));
    }

    // Review Focus 1. The late answer has no prefix and comes, with that of the release after it, while the next request signs in.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Late_answer_of_the_dcu_is_never_the_next_requests_result(bool nextIsForTheDcu)
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system);
        string target = nextIsForTheDcu ? Dcu : Meter(0);
        Guid before = ConnectionOf(system);

        dcu.HoldNextGet = true;
        RowState late = await ResultAsync(system, ClockOf(system, Dcu));
        RowState next = await ResultAsync(system, Serial(system, target));

        AssertTimedOut(late);
        AssertOwnSerial(next, target);
        Assert.Equal(before, ConnectionOf(system));
    }

    // Review Focus 1, with a DCU that answers the next sign-in before its late answer: that one then meets the next Get.
    [Fact]
    public async Task Late_answer_of_the_dcu_after_the_next_sign_in_is_never_the_next_requests_result()
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system, signsInFirst: true);

        dcu.HoldNextGet = true;
        RowState late = await ResultAsync(system, ClockOf(system, Dcu));
        RowState next = await ResultAsync(system, Serial(system, Dcu));

        AssertTimedOut(late);
        AssertOwnSerial(next, Dcu);
    }

    // The same with the DCU's first read, whose late answer meets the first request.
    [Fact]
    public async Task Late_answer_of_the_dcus_first_read_is_never_a_requests_result()
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system, signsInFirst: true, holdFirstGet: true);

        RowState next = await ResultAsync(system, Serial(system, Dcu));

        Assert.Single(system.OnlineDevices.Failures);
        AssertOwnSerial(next, Dcu);
    }

    // The first Set was carried out and the second refused: the late success must not be taken for the second one's.
    [Fact]
    public async Task Late_success_of_a_set_is_never_the_next_sets_result()
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system, signsInFirst: true);

        dcu.HoldNextSet = true;
        RowState late = await ResultAsync(system, SetClock(system, Clock));
        RowState refused = await ResultAsync(system, SetClock(system, UnknownClock));
        RowState last = await ResultAsync(system, SetClock(system, Clock));

        AssertTimedOut(late);
        Assert.Equal((Status.Failed, null), (refused.Status, refused.Error));
        Assert.NotNull(refused.ResultCode);
        AssertSucceeded(last);
    }

    // On a slow link the late answer comes before that of the next sign-in. A request that took it would leave its own answer to the
    // one after it, and so on through the whole queue.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Queue_behind_a_late_answer_succeeds(bool withMeters)
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system, linkDelay: TimeSpan.FromMilliseconds(100));
        string[] targets = [.. Enumerable.Range(0, 8).Select(i => withMeters && i % 3 != 2 ? Meter(i % 3) : Dcu)];

        dcu.HoldNextGet = true;
        Guid late = ClockOf(system, Dcu);
        Guid[] queued = [.. targets.Select(target => Serial(system, target))];
        RowState[] rows = await ResultAsync(system, queued);

        AssertTimedOut(system.Requests.Get(late));
        Assert.All(rows, AssertSucceeded);
        Assert.Equal(targets, rows.Select(SerialOf));
    }

    [Fact]
    public async Task Unreadable_answer_of_the_dcu_fails_with_a_declared_text()
    {
        await using ConnectorAndFleet system = await StartConnectorAsync("1");
        await using PlayedDcu dcu = await PlayedDcu.DialAsync(system);

        dcu.CutNextGet = true;
        RowState cut = await ResultAsync(system, Serial(system, Dcu));
        RowState next = await ResultAsync(system, Serial(system, Dcu));

        Assert.Equal((Status.Failed, DeviceProfileTexts.AnswerUnreadable.Default), (cut.Status, cut.Error));
        AssertOwnSerial(next, Dcu);
    }

    // The database goes away between the worker's own look at the profile and the sender's.
    [Fact]
    public async Task Dcu_whose_profile_cannot_be_read_is_not_sent_to()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        DeviceConnection connection = system.OnlineDevices.Gateways.Single().Connection;
        int signIns = system.GoldcardOf(0).SignIns;
        var work = new CosemWork(
            Guid.CreateVersion7(), system.Profiles.LinkOf(Dcu)!.Value.ProfileId, Dcu, CosemOperation.Get, 1, SerialNumber, 2, null, GatewayName: Dcu);

        system.Profiles.LinkThrows = true;
        CosemSendResult result = await system.Sender.SendAsync(connection, work, behindGateway: null, CancellationToken.None);

        Assert.Equal(new CosemSendResult(false, null, null, DeviceProfileTexts.RequestNotSent.Default), result);
        Assert.Equal(signIns, system.GoldcardOf(0).SignIns);
    }

    // The Set takes 15 bytes besides its text. The DCU's own limit, not its meters'.
    [Theory]
    [InlineData(113, true)]
    [InlineData(114, false)]
    public async Task A_request_over_the_pdu_size_is_not_sent(int length, bool sent)
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        system.Profiles.SetMaxPduSize(Dcu, 128);
        int signIns = system.GoldcardOf(0).SignIns;

        RowState row = await ResultAsync(system, SetText(system, Dcu, length));

        Assert.Equal((Status.Failed, sent ? null : DeviceProfileTexts.CosemRequestTooLarge.Default), (row.Status, row.Error));
        Assert.Equal(sent ? signIns + 1 : signIns, system.GoldcardOf(0).SignIns);
    }

    [Fact]
    public async Task A_meters_request_is_not_measured_by_the_dcus_pdu_size()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        system.Profiles.SetMaxPduSize(Dcu, 128);
        system.Profiles.SetMaxPduSize(Meter(0), 128);

        Assert.Null((await ResultAsync(system, SetText(system, Meter(0), 300))).Error);
    }

    // Review Focus 2.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Corrected_password_is_used_without_a_reconnect(bool byTheDcu)
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1, password: WrongPassword);
        string target = byTheDcu ? Dcu : Meter(0);
        RowState refused = await ResultAsync(system, Serial(system, target));

        system.Profiles.SetPassword(Dcu, Password);
        RowState row = await ResultAsync(system, Serial(system, target));

        Assert.Equal(Status.Failed, refused.Status);
        Assert.DoesNotContain(WrongPassword, refused.Error!, StringComparison.Ordinal);
        AssertSucceeded(row);
        Assert.Equal(target, SerialOf(row));
        Assert.Equal((1, 2), (system.GoldcardOf(0).Logins, system.GoldcardOf(0).RefusedSignIns));
    }

    // The password was cleared, say, while the DCU is connected: it is not signed in to with the one remembered from its login.
    [Fact]
    public async Task Dcu_that_is_no_longer_ready_is_not_sent_to()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 1);
        int signIns = system.GoldcardOf(0).SignIns;

        system.Profiles.AddGoldcardGateway(Dcu, Password, ready: false);
        RowState row = await ResultAsync(system, Serial(system, Dcu));

        Assert.Equal((Status.Failed, DeviceProfileTexts.MeterNotReady.Default), (row.Status, row.Error));
        Assert.Equal((signIns, 0), (system.GoldcardOf(0).SignIns, system.GoldcardOf(0).RefusedSignIns));
    }

    [Fact]
    public async Task Due_meters_are_read_through_the_dcu()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await using (await system.MeterSessions.EnterAsync(Dcu, CancellationToken.None))
        {
            // The check for due meters follows the DCU's own read, which waits for this lock.
            await system.AddGoldcardAsync(3);
            system.Profiles.SetLastRead(Meter(0), TimeSpan.FromHours(25));
            system.Profiles.SetLastRead(Meter(2), TimeSpan.FromHours(26));
        }

        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 3, wait);

        Assert.Equal([Dcu, Meter(2), Meter(0)], system.Profiles.Reads.Select(read => read.Reading.LogicalDeviceName));
        Assert.Equal([Dcu, Meter(2), Meter(0)], system.Profiles.Reads.Select(read => read.Reading.SerialNumber));
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal((1, 0), (system.GoldcardOf(0).MostRequestsAtOnce, system.GoldcardOf(0).RefusedRequests));
    }

    [Fact]
    public async Task Dcu_that_hangs_up_hands_back_unsent_requests()
    {
        await using ConnectorAndFleet system = await StartAsync(meters: 2);
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter(0), CancellationToken.None);
        Guid claimed = Serial(system, Meter(0));
        await system.Requests.WaitForAsync(claimed, status => status == Status.Claimed, wait);
        Guid waiting = Serial(system, Meter(1));

        await system.StopFleetsAsync();
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);
        await session.DisposeAsync();
        await system.Requests.WaitForAsync(claimed, status => status == Status.Pending, wait);

        Assert.Equal((Status.Pending, 0), (system.Requests.Get(waiting).Status, system.Requests.Get(waiting).Claims));

        await system.RestartFleetsAsync();
        RowState[] rows = await ResultAsync(system, [claimed, waiting]);

        Assert.All(rows, AssertSucceeded);
        Assert.Equal([Meter(0), Meter(1)], rows.Select(SerialOf));
        Assert.Equal((1, 2, 1), (system.Requests.Releases, rows[0].Claims, rows[1].Claims));
    }

    // A device that signs in with a password takes another way to the socket; the zone counts there too.
    [Fact]
    public async Task Dcu_with_a_time_zone_gets_local_time()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGoldcardAsync(meters: 1);
        system.Profiles.SetClockTimeZone(Dcu, "Asia/Tehran");

        AssertSucceeded(await ResultAsync(system, system.Requests.Add(Dcu, CosemOperation.Set, 8, Clock, 2, CosemData.HesTimeNowMarker)));
        RowState read = await ResultAsync(system, ClockOf(system, Dcu));

        CosemDateTime clock = CosemDateTime.FromBytes(Convert.FromHexString(ValueOf(read))).Value;
        Assert.Null(clock.DeviationMinutes);
        Assert.Equal(210, Math.Round((clock.DateTime - DateTime.UtcNow).TotalMinutes));
    }

    private static string Meter(int index) => $"{175_800_006_421 + index}";

    private static Guid Serial(ConnectorAndFleet system, string name) => system.Requests.Add(name, CosemOperation.Get, 1, SerialNumber, 2);

    private static Guid ClockOf(ConnectorAndFleet system, string name) => system.Requests.Add(name, CosemOperation.Get, 8, Clock, 2);

    /// <summary>Sets this clock of the DCU to 3 February 2031.</summary>
    private static Guid SetClock(ConnectorAndFleet system, string obis)
        => system.Requests.Add(
            Dcu, CosemOperation.Set, 8, obis, 2, CosemData.OctetString(CosemDateTime.UtcNow(new DateTime(2031, 2, 3, 4, 5, 6, DateTimeKind.Utc)).ToBytes()));

    /// <summary>Writes a text of <paramref name="length"/> characters to an object nobody has: a device that gets it answers with a refusal.</summary>
    private static Guid SetText(ConnectorAndFleet system, string name, int length)
        => system.Requests.Add(name, CosemOperation.Set, 1, "0-0:96.99.99.255", 2, $"<String Value=\"{new string('a', length)}\" />");

    private static string ValueOf(RowState row) => XElement.Parse(row.ResultXml!).Attribute("Value")!.Value;

    private static string SerialOf(RowState row) => Encoding.ASCII.GetString(Convert.FromHexString(ValueOf(row)));

    private static void AssertSucceeded(RowState row) => Assert.Equal((Status.Succeeded, null, null), (row.Status, row.ResultCode, row.Error));

    private static void AssertTimedOut(RowState row)
        => Assert.Equal((Status.Failed, null, DeviceProfileTexts.MeterTimedOut.Default), (row.Status, row.ResultXml, row.Error));

    private static void AssertOwnSerial(RowState row, string name)
    {
        AssertSucceeded(row);
        Assert.Equal(name, SerialOf(row));
    }

    private static async Task<RowState> ResultAsync(ConnectorAndFleet system, Guid id) => await system.Requests.WaitForFinalAsync(id, wait);

    private static Task<RowState[]> ResultAsync(ConnectorAndFleet system, IReadOnlyList<Guid> ids)
        => Task.WhenAll(ids.Select(id => system.Requests.WaitForFinalAsync(id, wait)));

    private static Task<ConnectorAndFleet> StartConnectorAsync(string receiveTimeoutSeconds)
        => ConnectorAndFleet.StartConnectorAsync(new() { ["Sergin:Connector:ReceiveTimeoutSeconds"] = receiveTimeoutSeconds });

    private static async Task<ConnectorAndFleet> StartAsync(
        int meters, Dictionary<string, string?>? simulator = null, string password = Password, string receiveTimeoutSeconds = "5")
    {
        ConnectorAndFleet system = await StartConnectorAsync(receiveTimeoutSeconds);
        await system.AddGoldcardAsync(meters, simulator, password);
        await WaitForSlotsAsync(system);
        return system;
    }

    /// <summary>The DCU has been read, or could not be, and takes requests.</summary>
    private static Task WaitForSlotsAsync(ConnectorAndFleet system)
        => system.WaitForAsync(online => online.Gateways.Any(gateway => gateway.Name == Dcu && gateway.Slots is not null), wait);

    private static Guid ConnectionOf(ConnectorAndFleet system)
    {
        Assert.True(system.OnlineDevices.TryGetConnected(Dcu, out DeviceConnection? connection, out _));
        return connection.Id;
    }

    /// <summary>
    /// A DCU with two meters played by the test, which can answer a Get or Set too late. It holds that answer back until the next
    /// sign-in is on its way. Its other answers wait behind it, unless it signs in first: then the sign-in is answered at once and
    /// the held answer goes out right before that of the next Get or Set.
    /// </summary>
    private sealed class PlayedDcu : IAsyncDisposable
    {
        private const int WrapperHeaderLength = 8;
        private const int MeterCount = 2;
        private const byte AssociationRequest = 0x60;
        private const byte ReleaseRequest = 0x62;
        private const byte GetRequest = 0xC0;
        private const byte SetRequest = 0xC1;

        private readonly TcpClient client = new() { NoDelay = true };
        private readonly SimulatedMeterServer own = ServerOf(Dcu, isGateway: true);
        private readonly SimulatedMeterServer[] meters = [.. Enumerable.Range(0, MeterCount).Select(i => ServerOf(Meter(i), isGateway: false))];
        private readonly Channel<(byte[] Frame, long SentAt, Task? HeldUntil)> requests = Channel.CreateUnbounded<(byte[], long, Task?)>();
        private readonly Channel<(byte[] Frame, long SentAt)> line = Channel.CreateUnbounded<(byte[], long)>();
        private readonly bool signsInFirst;
        private readonly TimeSpan linkDelay;
        private Task running = Task.CompletedTask;

        private PlayedDcu(bool signsInFirst, TimeSpan linkDelay) => (this.signsInFirst, this.linkDelay) = (signsInFirst, linkDelay);

        /// <summary>The service tag of each request so far, without a meter's prefix.</summary>
        public ConcurrentQueue<byte> Received { get; } = new();

        public volatile bool HoldNextGet;
        public volatile bool HoldNextSet;

        /// <summary>The next Get is answered with its first bytes only.</summary>
        public volatile bool CutNextGet;

        /// <summary>Registers the DCU and its meters, connects, and waits until requests are taken.</summary>
        public static async Task<PlayedDcu> DialAsync(
            ConnectorAndFleet system, bool signsInFirst = false, bool holdFirstGet = false, TimeSpan linkDelay = default)
        {
            system.Profiles.AddGoldcardGateway(Dcu, Password);
            foreach (string meter in Enumerable.Range(0, MeterCount).Select(Meter))
            {
                system.Profiles.AddBehindGoldcard(meter, Dcu, Encoding.ASCII.GetBytes(meter));
                system.Profiles.SetLastRead(meter, TimeSpan.Zero);
            }

            var dcu = new PlayedDcu(signsInFirst, linkDelay) { HoldNextGet = holdFirstGet };
            await dcu.client.ConnectAsync(IPAddress.Loopback, system.GoldcardPort);
            await dcu.client.GetStream().WriteAsync(GoldcardMessages.Login(Dcu, 9, shortLength: false));
            dcu.running = Task.WhenAll(dcu.ReceiveAsync(), dcu.AnswerAsync(), dcu.SendAsync());
            await WaitForSlotsAsync(system);
            return dcu;
        }

        private static SimulatedMeterServer ServerOf(string number, bool isGateway)
            => new(number, isGateway, MeterState.CreateNew(90_000_005, 1000, TimeProvider.System), Password, TimeProvider.System);

        private async Task ReceiveAsync()
        {
            TaskCompletionSource? holding = null;
            try
            {
                while (await SimulatedMeter.ReadFrameAsync(client.GetStream(), CancellationToken.None) is { } frame)
                {
                    if (GoldcardMessages.IsAnyAnswer(frame))
                    {
                        continue;
                    }

                    byte service = ServiceOf(frame);
                    Received.Enqueue(service);
                    if (service == GetRequest && HoldNextGet || service == SetRequest && HoldNextSet)
                    {
                        (HoldNextGet, HoldNextSet) = (false, false);
                        holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        requests.Writer.TryWrite((frame, Stopwatch.GetTimestamp(), holding.Task));
                        continue;
                    }

                    if (service == AssociationRequest)
                    {
                        holding?.TrySetResult();
                    }

                    requests.Writer.TryWrite((frame, Stopwatch.GetTimestamp(), null));
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // Closed by either side.
            }

            holding?.TrySetResult();
            requests.Writer.Complete();
        }

        private async Task AnswerAsync()
        {
            byte[]? late = null;
            await foreach ((byte[] frame, long sentAt, Task? heldUntil) in requests.Reader.ReadAllAsync())
            {
                await TravelAsync(sentAt);
                byte[] answer = AnswerTo(frame);
                if (heldUntil is not null && signsInFirst)
                {
                    late = answer;
                    continue;
                }

                await (heldUntil ?? Task.CompletedTask);
                if (late is not null && ServiceOf(frame) is GetRequest or SetRequest)
                {
                    Enqueue(late);
                    late = null;
                }

                Enqueue(answer);
            }

            line.Writer.Complete();
        }

        private void Enqueue(byte[] frame) => line.Writer.TryWrite((frame, Stopwatch.GetTimestamp()));

        private async Task SendAsync()
        {
            await foreach ((byte[] frame, long sentAt) in line.Reader.ReadAllAsync())
            {
                await TravelAsync(sentAt);
                try
                {
                    await client.GetStream().WriteAsync(frame);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException)
                {
                    // Closed by either side; the rest is for nobody.
                }
            }
        }

        /// <summary>Each direction of the link takes this long.</summary>
        private async Task TravelAsync(long sentAt)
        {
            TimeSpan left = linkDelay - Stopwatch.GetElapsedTime(sentAt);
            if (left > TimeSpan.Zero)
            {
                await Task.Delay(left);
            }
        }

        private byte[] AnswerTo(byte[] frame)
        {
            if (GatewayFrame.TryUnwrap(frame, out byte networkId, out byte[] address, out byte[] inner))
            {
                SimulatedMeterServer meter = meters[Enumerable.Range(0, MeterCount).Single(i => Meter(i) == Encoding.ASCII.GetString(address))];
                return GatewayFrame.WrapResponse(meter.Handle(inner)!, networkId, address);
            }

            byte[] answer = own.Handle(frame)!;
            byte service = ServiceOf(frame);
            if (service is AssociationRequest or ReleaseRequest)
            {
                // The meters are signed in to and out of with the DCU.
                Array.ForEach(meters, meter => meter.Handle(frame));
            }

            if (service == GetRequest && CutNextGet)
            {
                // Its kind and invoke id are whole, so it is taken for the answer.
                CutNextGet = false;
                return [.. answer[..(WrapperHeaderLength - 2)], 0, 3, .. answer[WrapperHeaderLength..(WrapperHeaderLength + 3)]];
            }

            return answer;
        }

        private static byte ServiceOf(byte[] frame)
            => GatewayFrame.TryUnwrap(frame, out _, out _, out byte[] inner) ? inner[WrapperHeaderLength] : frame[WrapperHeaderLength];

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await running;
        }
    }
}
