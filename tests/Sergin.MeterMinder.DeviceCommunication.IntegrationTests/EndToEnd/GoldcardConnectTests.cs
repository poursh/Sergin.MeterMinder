using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>
/// A Goldcard DCU dials the second listener: it is identified by its login, signed in to with its password and read, and its
/// heartbeats are answered meanwhile. Some tests play the DCU with a raw socket, to send what the simulated one never would.
/// </summary>
public class GoldcardConnectTests
{
    private const string Dcu = ConnectorAndFleet.FirstGoldcard;
    private const string Meter = ConnectorAndFleet.FirstGoldcardMeter;
    private const string OtherDcu = "GCED90000006";
    private const string Password = "12345678";
    private const string WrongPassword = "not-the-one";

    // The vendor's own frames, with the lengths that are too short.
    private const string VendorLogin = "00010001000100120A010C4743454439303030303030350011098ECF";
    private const string VendorHeartbeat = "00010001000100120C010C4743454439303030303030351109DE05";
    private const string LoginAnswer = "0001000100010012AA030C474345443930303030303035000000";
    private const string HeartbeatAnswer = "0001000100010011CC030C4743454439303030303030350000";

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task Dcu_logs_in_and_its_clock_serial_and_firmware_are_recorded(string shortLengths)
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.ObjectLists.DueFirmware = "1.0.0";
        await system.AddGoldcardAsync(1, new() { ["GoldcardGateways:ShortLengths"] = shortLengths, ["GoldcardGateways:HeartbeatSeconds"] = "0.2" });

        await AssertTheDcuIsReadAsync(system);

        // A heartbeat answered after the read shows that the connection goes on, and that no further read is on its way.
        int answered = system.GoldcardOf(0).HeartbeatAnswers;
        await system.WaitForAsync(_ => system.GoldcardOf(0).HeartbeatAnswers >= answered + 2, wait);
        Assert.Equal(1, system.GoldcardOf(0).Logins);
        Assert.Equal(0, system.ObjectLists.DueAsked);
        Assert.Empty(system.ObjectLists.Stored);
        Assert.Equal([Dcu], system.OnlineDevices.Gateways.Select(gateway => gateway.Name));
        Assert.Equal(1, Assert.Single(system.OnlineDevices.Gateways).Slots?.Free);
    }

    [Fact]
    public async Task Unknown_number_and_pending_profile_are_refused_without_an_answer()
    {
        using var logs = new Logs();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: logs.Collect);
        system.Profiles.AddGoldcardGateway(OtherDcu, Password, ready: false);

        foreach (string number in new[] { Dcu, OtherDcu })
        {
            await AssertRefusedAsync(system.GoldcardPort, Login(number));
            Assert.Single(logs.Entries, entry => entry.EventName == "device-communication.identification.unknown-dcu" && entry.Line.Contains(number, StringComparison.Ordinal));
        }

        Assert.Equal(0, system.OnlineDevices.OnlineCount);
    }

    [Fact]
    public async Task Name_of_a_fid2_profile_is_refused()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        string meter = ConnectorAndFleet.NameOf(10_000_001);
        string gateway = ConnectorAndFleet.GatewayNameOf(1);
        system.Profiles.AddReady(meter);
        system.Profiles.AddGateway(gateway);

        foreach (string name in new[] { meter, gateway })
        {
            await AssertRefusedAsync(system.GoldcardPort, Login(name));
        }

        Assert.Equal(0, system.OnlineDevices.OnlineCount);
    }

    // The meter's number is known, but only its DCU has a connection.
    [Fact]
    public async Task Number_of_a_meter_behind_a_dcu_is_refused()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);
        system.Profiles.AddBehindGoldcard(Meter, Dcu, Encoding.ASCII.GetBytes(Meter));

        await AssertRefusedAsync(system.GoldcardPort, Login(Meter));
    }

    [Fact]
    public async Task Fid2_meter_on_the_goldcard_port_is_refused()
    {
        const uint serial = 10_000_001;
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddReady(ConnectorAndFleet.NameOf(serial));
        var server = new SimulatedMeterServer(
            new MeterIdentity("SRG", 90, MeterType.SinglePhase, 7, 2026, serial), MeterState.CreateNew(serial, 1000, TimeProvider.System),
            new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System);

        await AssertRefusedAsync(system.GoldcardPort, server.ConnectivityPushMessages().Single());

        Assert.Equal(0, system.OnlineDevices.OnlineCount);
        Assert.Null(system.Profiles.HighestPushCounter(ConnectorAndFleet.NameOf(serial)));
    }

    [Fact]
    public async Task Goldcard_dcu_on_the_fid2_port_is_refused()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);

        await AssertRefusedAsync(system.Port, Login(Dcu));

        Assert.Equal(0, system.OnlineDevices.OnlineCount);
    }

    [Fact]
    public async Task Heartbeat_before_a_login_is_refused()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);

        await AssertRefusedAsync(system.GoldcardPort, Heartbeat(Dcu));
    }

    [Fact]
    public async Task Silent_connection_is_closed_after_the_identification_timeout()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(new() { ["Sergin:Connector:IdentificationTimeoutSeconds"] = "1" });
        var clock = Stopwatch.StartNew();
        using RawDcu dcu = await RawDcu.ConnectAsync(system.GoldcardPort);

        Assert.Empty(await dcu.ReadToEndAsync());

        Assert.True(clock.Elapsed > TimeSpan.FromMilliseconds(800), $"Closed after {clock.Elapsed}.");
    }

    [Fact]
    public async Task Wrong_password_fails_the_read_and_keeps_the_connection()
    {
        using var logs = new Logs();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: logs.Collect);
        await system.AddGoldcardAsync(1, new() { ["GoldcardGateways:HeartbeatSeconds"] = "0.2" }, WrongPassword);

        await system.WaitForAsync(online => online.Failures.Count == 1, wait);

        DeviceFailure failure = Assert.Single(system.OnlineDevices.Failures);
        Assert.Equal((Dcu, "associate-and-read"), (failure.LogicalDeviceName, failure.Step));
        int answered = system.GoldcardOf(0).HeartbeatAnswers;
        await system.WaitForAsync(_ => system.GoldcardOf(0).HeartbeatAnswers >= answered + 2, wait);
        Assert.Equal([Dcu], system.OnlineDevices.ConnectedNames);
        Assert.Equal((1, 0, 1), (system.GoldcardOf(0).Logins, system.GoldcardOf(0).SignIns, system.GoldcardOf(0).RefusedSignIns));
        Assert.Empty(system.Profiles.Reads);
        logs.AssertNever(WrongPassword);
        Assert.DoesNotContain(WrongPassword, failure.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Heartbeat_is_answered_during_a_slow_read()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGoldcardAsync(
            1, new() { ["GoldcardGateways:HeartbeatSeconds"] = "0.2", ["GoldcardGateways:ResponseDelayMilliseconds"] = "1500" });

        await system.WaitForAsync(_ => system.GoldcardOf(0) is { SignIns: 1, HeartbeatAnswers: >= 2 }, wait);

        Assert.Empty(system.OnlineDevices.LastReadings);
        await AssertTheDcuIsReadAsync(system);
    }

    // One before each answer: the Connector waits for that answer when the heartbeat comes.
    [Fact]
    public async Task Heartbeat_is_never_an_answer()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGoldcardAsync(1, new() { ["GoldcardGateways:HeartbeatDuringReads"] = "true" });

        await AssertTheDcuIsReadAsync(system);

        await system.WaitForAsync(_ => system.GoldcardOf(0).HeartbeatAnswers >= 5, wait);
    }

    [Fact]
    public async Task Heartbeat_with_another_number_closes_the_connection()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);
        system.Profiles.AddGoldcardGateway(OtherDcu, Password);
        using RawDcu dcu = await RawDcu.ConnectAsync(system.GoldcardPort);
        await dcu.LogInAsync();
        await dcu.SendAsync(Heartbeat(Dcu));
        Assert.Equal(HeartbeatAnswer, await dcu.ReadAnswerAsync());

        await dcu.SendAsync(Heartbeat(OtherDcu));

        Assert.DoesNotContain(await dcu.ReadToEndAsync(), IsAnswer);
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);
    }

    [Fact]
    public async Task Repeated_login_is_answered()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);
        using RawDcu dcu = await RawDcu.ConnectAsync(system.GoldcardPort);
        await dcu.LogInAsync();

        await dcu.SendAsync(Login(Dcu));

        Assert.Equal(LoginAnswer, await dcu.ReadAnswerAsync());
        await system.WaitForAsync(online => online.OnlineCount == 1, wait);
    }

    [Fact]
    public async Task Repeated_login_with_another_number_closes_the_connection()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);
        system.Profiles.AddGoldcardGateway(OtherDcu, Password);
        using RawDcu dcu = await RawDcu.ConnectAsync(system.GoldcardPort);
        await dcu.LogInAsync();

        await dcu.SendAsync(Login(OtherDcu));

        Assert.DoesNotContain(await dcu.ReadToEndAsync(), IsAnswer);
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);
    }

    // The library logs the frames it sends, and nothing on this line is encrypted.
    [Fact]
    public async Task A_secret_value_is_sent_and_never_logged()
    {
        const string secret = "S3cretS3cret";
        using var logs = new Logs();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: logs.Collect);
        await system.AddGoldcardAsync(1);
        await AssertTheDcuIsReadAsync(system);

        string value = TestCosemSecrets.Protector.Protect($"<String Value=\"{secret}\" />");
        Guid sent = system.Requests.Add(
            Dcu, CosemOperation.Set, 1, "0-0:96.50.30.255", 2, value, valueIsProtected: true, standard: "goldcard-dcu");
        InMemoryCosemRequestQueue.RowState answered = await system.Requests.WaitForFinalAsync(sent, wait);
        Guid other = system.Requests.Add(
            Dcu, CosemOperation.Set, 1, "0-0:96.50.30.255", 2, "not protected here", valueIsProtected: true, standard: "goldcard-dcu");
        InMemoryCosemRequestQueue.RowState unsent = await system.Requests.WaitForFinalAsync(other, wait);

        // The DCU's own answer, so the value went out.
        Assert.Null(answered.Error);
        Assert.Equal(DeviceProfileTexts.RequestNotSent.Default, unsent.Error);
        logs.AssertNever(secret);
    }

    [Theory]
    [InlineData("<String Value=\"S3cretS3cret\" />", "<Hidden />", null)]
    [InlineData("<OctetString Value=\"533363726574533363726574\" />", "<Hidden />", null)]
    [InlineData("<Structure Qty=\"01\"><String Value=\"S3cretS3cret\" /></Structure>", null, "secret")]
    public async Task A_secret_answer_is_hidden_before_it_is_stored(string answer, string? stored, string? error)
    {
        using var logs = new Logs();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: services =>
        {
            logs.Collect(services);
            services.AddSingleton<ICosemRequestSender>(new FixedAnswer(answer));
        });
        await system.AddGoldcardAsync(1);
        await AssertTheDcuIsReadAsync(system);

        Guid id = system.Requests.Add(Dcu, CosemOperation.Get, 1, "0-0:96.50.30.255", 2, standard: "goldcard-dcu");
        InMemoryCosemRequestQueue.RowState row = await system.Requests.WaitForFinalAsync(id, wait);

        Assert.Equal((stored, error is null ? null : DeviceProfileTexts.CosemSecretUnreadable.Default), (row.ResultXml, row.Error));
        logs.AssertNever("S3cretS3cret");
    }

    private sealed class FixedAnswer(string xml) : ICosemRequestSender
    {
        public Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
            => Task.FromResult(new CosemSendResult(true, null, xml, null));
    }

    // Confirmed, the DCU would send the next block and forget this one, which nobody stored.
    [Fact]
    public async Task Push_is_never_confirmed_and_never_an_answer()
    {
        using var logs = new Logs();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(configure: logs.Collect);
        await system.AddGoldcardAsync(1, new() { ["GoldcardGateways:PushDuringReads"] = "true", ["GoldcardGateways:HeartbeatSeconds"] = "0.2" });

        await AssertTheDcuIsReadAsync(system);
        int pushed = system.GoldcardOf(0).PushesSent;
        await system.WaitForAsync(_ => system.GoldcardOf(0).PushesSent >= pushed + 2, wait);

        Assert.True(pushed > 1);
        Assert.Equal(0, system.GoldcardOf(0).Confirmations);
        Logs.Entry warning = Assert.Single(logs.Entries, entry => entry.EventName == "device-communication.goldcard.push-dropped");
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(Dcu, warning.Line, StringComparison.Ordinal);
        logs.AssertNever(Meter);
        logs.AssertNever(Password);
    }

    [Fact]
    public async Task Both_listeners_serve_at_once()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1);
        await system.AddGoldcardAsync(1);

        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 2, wait);

        string meter = ConnectorAndFleet.NameOf(10_000_001);
        Assert.Equal([Dcu, meter], system.OnlineDevices.ConnectedNames.Order(StringComparer.Ordinal));
        Assert.Equal([Dcu, meter], system.OnlineDevices.LastReadings.Select(reading => reading.LogicalDeviceName).Order(StringComparer.Ordinal));
        Assert.Empty(system.OnlineDevices.Failures);
    }

    // Review Focus 4. The heartbeat that came with the login is answered too, after it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_split_or_joined_with_a_heartbeat_is_accepted(bool joined)
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);
        using RawDcu dcu = await RawDcu.ConnectAsync(system.GoldcardPort);
        byte[] bytes = Convert.FromHexString(VendorLogin + VendorHeartbeat);

        foreach (byte[] part in joined ? [bytes] : bytes.Chunk(1))
        {
            await dcu.SendAsync(part);
            await Task.Delay(joined ? 0 : 1);
        }

        Assert.Equal([LoginAnswer, HeartbeatAnswer], [await dcu.ReadAnswerAsync(), await dcu.ReadAnswerAsync()]);
        await system.WaitForAsync(online => online.ConnectedNames.Contains(Dcu), wait);
    }

    // Review Focus 3. The line dropped, but the Connector has not noticed: the old socket still looks open.
    [Fact]
    public async Task Redial_replaces_the_old_socket()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddGoldcardGateway(Dcu, Password);
        using RawDcu old = await RawDcu.ConnectAsync(system.GoldcardPort);
        await old.LogInAsync();
        await system.WaitForAsync(online => online.OnlineCount == 1, wait);
        (DeviceConnection first, _) = Connection(system);

        await system.AddGoldcardAsync(1, new() { ["GoldcardGateways:HeartbeatSeconds"] = "0.2" });

        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 1, wait);
        await old.ReadToEndAsync();
        int answered = system.GoldcardOf(0).HeartbeatAnswers;
        await system.WaitForAsync(_ => system.GoldcardOf(0).HeartbeatAnswers >= answered + 2, wait);
        Assert.False(first.IsConnected);
        Assert.NotSame(first, Connection(system).Connection);
        Assert.Equal([Dcu], system.OnlineDevices.ConnectedNames);
        Assert.Single(system.OnlineDevices.ConnectedDevices);
        Assert.Equal(1, Assert.Single(system.OnlineDevices.Gateways).Slots?.Free);
        Assert.Equal(1, system.GoldcardOf(0).Logins);
    }

    [Fact]
    public async Task Meter_behind_the_dcu_is_read_with_the_dcus_sign_in()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGoldcardAsync(2);
        await AssertTheDcuIsReadAsync(system);
        int signIns = system.GoldcardOf(0).SignIns;
        DeviceEndpoint? endpoint = await system.Profiles.FindByProfileAsync(system.Profiles.LinkOf(Meter)!.Value.ProfileId, CancellationToken.None);
        (DeviceConnection connection, DateTime connectedAtUtc) = Connection(system);

        bool read = await system.MeterReader.ReadAsync(endpoint!, connection, connectedAtUtc, CancellationToken.None);

        Assert.True(read);
        Assert.Empty(system.OnlineDevices.Failures);
        DeviceReading reading = Assert.Single(system.OnlineDevices.LastReadings, r => r.LogicalDeviceName == Meter);
        Assert.Equal(Meter, reading.SerialNumber);
        Assert.NotNull(reading.EnergyWh);
        Assert.Equal((signIns + 2, 0), (system.GoldcardOf(0).SignIns, system.GoldcardOf(0).RefusedRequests));
    }

    [Fact]
    public async Task Endpoint_prints_no_password()
    {
        var directory = new InMemoryDeviceDirectory();
        directory.AddGoldcardGateway(Dcu, Password);
        DeviceEndpoint? endpoint = await directory.FindReadyByNameAsync(Dcu, CancellationToken.None);

        Assert.Equal($"DeviceEndpoint {{ ProfileId = {endpoint!.ProfileId}, LogicalDeviceName = {Dcu} }}", endpoint.ToString());
    }

    /// <summary>The Connector closes a new connection that starts with these bytes, and sends nothing on it.</summary>
    private static async Task AssertRefusedAsync(int port, byte[] first)
    {
        using RawDcu dcu = await RawDcu.ConnectAsync(port);
        await dcu.SendAsync(first);

        Assert.Empty(await dcu.ReadToEndAsync());
    }

    private static async Task AssertTheDcuIsReadAsync(ConnectorAndFleet system)
    {
        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 1, wait);

        DeviceReading reading = Assert.Single(system.OnlineDevices.LastReadings);
        Assert.Equal((Dcu, Dcu), (reading.LogicalDeviceName, reading.SerialNumber));
        Assert.InRange(reading.MeterClock, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Null(reading.EnergyWh);
        (Guid profileId, DeviceReading recorded) = Assert.Single(system.Profiles.Reads);
        Assert.Same(reading, recorded);
        Assert.Equal((profileId, "1.0.0"), system.Profiles.Firmwares.Select(f => (f.ProfileId, f.Raw)).Single());
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal([Dcu], system.OnlineDevices.ConnectedNames);
    }

    private static (DeviceConnection Connection, DateTime ConnectedAtUtc) Connection(ConnectorAndFleet system)
    {
        Assert.True(system.OnlineDevices.TryGetConnected(Dcu, out DeviceConnection? connection, out DateTime connectedAtUtc));
        return (connection, connectedAtUtc);
    }

    private static bool IsAnswer(string frame) => frame[16..18] is "AA" or "CC";

    private static byte[] Login(string number) => Frame($"0A01{Text(number)}0011090000");

    private static byte[] Heartbeat(string number) => Frame($"0C01{Text(number)}11090000");

    private static byte[] Frame(string apdu) => Convert.FromHexString($"000100010001{apdu.Length / 2:X4}{apdu}");

    private static string Text(string text) => $"{text.Length:X2}{Convert.ToHexString(Encoding.ASCII.GetBytes(text))}";

    /// <summary>A DCU played by the test: it sends what it is told, and answers no request.</summary>
    private sealed class RawDcu : IDisposable
    {
        private readonly TcpClient client = new() { NoDelay = true };

        public static async Task<RawDcu> ConnectAsync(int port)
        {
            var dcu = new RawDcu();
            await dcu.client.ConnectAsync(IPAddress.Loopback, port);
            return dcu;
        }

        public async Task SendAsync(byte[] bytes) => await client.GetStream().WriteAsync(bytes);

        public async Task LogInAsync()
        {
            await SendAsync(Convert.FromHexString(VendorLogin));
            Assert.Equal(LoginAnswer, await ReadAnswerAsync());
        }

        /// <summary>The next answer to a login or heartbeat, past the requests the Connector sends meanwhile.</summary>
        public async Task<string> ReadAnswerAsync()
        {
            while (await ReadFrameAsync() is { } frame)
            {
                if (IsAnswer(frame))
                {
                    return frame;
                }
            }

            throw new InvalidOperationException("The connection closed before the answer.");
        }

        /// <summary>Every frame until the Connector closes the connection.</summary>
        public async Task<IReadOnlyList<string>> ReadToEndAsync()
        {
            var frames = new List<string>();
            while (await ReadFrameAsync() is { } frame)
            {
                frames.Add(frame);
            }

            return frames;
        }

        private async Task<string?> ReadFrameAsync()
        {
            using var limit = new CancellationTokenSource(wait);
            byte[] header = new byte[8];
            try
            {
                await client.GetStream().ReadExactlyAsync(header, limit.Token);
                byte[] apdu = new byte[(header[6] << 8) | header[7]];
                await client.GetStream().ReadExactlyAsync(apdu, limit.Token);
                return Convert.ToHexString([.. header, .. apdu]);
            }
            catch (IOException)
            {
                // Closed, or reset because the Connector had not read everything.
                return null;
            }
        }

        public void Dispose() => client.Dispose();
    }

    /// <summary>Every line the Connector logs, the library's included, whatever its level.</summary>
    private sealed class Logs : ILoggerProvider
    {
        private readonly ConcurrentQueue<Entry> entries = new();

        public IReadOnlyCollection<Entry> Entries => entries;

        public void Collect(IServiceCollection services)
            => services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(this));

        /// <summary>Neither as text nor as the hex of its bytes, with or without spaces between them.</summary>
        public void AssertNever(string secret)
        {
            string hex = Convert.ToHexString(Encoding.ASCII.GetBytes(secret));
            Assert.NotEmpty(entries);
            Assert.DoesNotContain(entries, entry => entry.Line.Contains(secret, StringComparison.Ordinal)
                || entry.Line.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal)
                    .Contains(hex, StringComparison.OrdinalIgnoreCase));
        }

        public ILogger CreateLogger(string categoryName) => new Recorder(entries);

        public void Dispose()
        {
            // The entries are read after the host is gone too.
        }

        public sealed record Entry(LogLevel Level, string? EventName, string Line);

        private sealed class Recorder(ConcurrentQueue<Entry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => entries.Enqueue(new Entry(logLevel, eventId.Name, $"{formatter(state, exception)} {exception}"));
        }
    }
}
