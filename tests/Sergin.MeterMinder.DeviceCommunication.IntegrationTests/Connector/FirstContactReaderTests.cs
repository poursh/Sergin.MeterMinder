using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.Dlms.Server.Connections;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.SharedKernel.Infrastructure.Times;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

public sealed class FirstContactReaderTests : IDisposable
{
    private static readonly MeterIdentity identity = new("SRG", 90, MeterType.SinglePhase, 7, 2026, 10000001);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(20));

    public FirstContactReaderTests() => listener.Start();

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        stop.Dispose();
    }

    // The reader works on the connection it is handed, never one looked up by name: a meter that redials during
    // its own first read would otherwise get two associations interleaved, or a replayed push would be read.
    [Fact]
    public async Task Reader_ReadsOverTheConnectionItWasHanded()
    {
        var state = MeterState.CreateNew(identity.Serial, 1000, TimeProvider.System);
        state.InstallationPushSent = true;
        var meter = new SimulatedMeter(identity, state, new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System, NullLogger.Instance);
        Task running = meter.RunAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, stop.Token);
        TcpClient accepted = await listener.AcceptTcpClientAsync(stop.Token);
        using var client = new ClientConnection(accepted, new ConnectionOptions { IsUnsolicitedFrame = ConnectorFrames.IsPush });
        await client.WaitForFrameAsync(TimeSpan.FromSeconds(5), stop.Token);
        using var connection = new DeviceConnection(identity.LogicalDeviceName, client);
        var directory = new InMemoryDeviceDirectory();
        Guid profileId = directory.AddReady(identity.LogicalDeviceName);
        var identified = new IdentifiedDevices();
        identified.Remember((await directory.FindReadyAsync(identity.SystemTitle, stop.Token))!);
        using var online = new OnlineDevices(NullLogger<OnlineDevices>.Instance);
        var clock = new DefaultDateTimeProvider();
        var meterReader = new MeterReader(directory, online, new InMemoryObjectListStore(), new MeterSessions(), new GatewayInvokeIds(), clock, NullLogger<MeterReader>.Instance);
        var reader = new FirstContactReader(identified, online, meterReader, clock, NullLogger<FirstContactReader>.Instance);

        await reader.OnConnectedAsync(connection, stop.Token);

        Assert.Empty(online.Failures);
        Assert.Equal(identity.SerialNumber, Assert.Single(online.LastReadings).SerialNumber);
        Assert.Equal(profileId, Assert.Single(directory.Reads).ProfileId);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public void ConnectorFrames_APushGoesToThePreEstablishedClient()
    {
        Assert.True(ConnectorFrames.IsPush(WrapperFrame.Build(1, 102, [0x0F])));
        Assert.False(ConnectorFrames.IsPush(WrapperFrame.Build(1, 1, [0xC4])));
        Assert.False(ConnectorFrames.IsPush([0x00, 0x01]));
    }

    // A NUL in it could not be stored in the outbox's jsonb, and the read would never be recorded.
    [Theory]
    [InlineData("3130303031303031")]
    [InlineData("31303030313030310000")]
    [InlineData("20313030303130303120")]
    public void ParseSerial_drops_the_padding(string hex) => Assert.Equal("10001001", MeterReader.ParseSerial(hex));

    // Blue Book sign, pinned (final review, decision 3): local 01:30 with deviation -210 is 22:00 UTC the day before.
    [Fact]
    public void ParseClock_AddsTheDeviationToTheLocalTime()
    {
        (DateTimeOffset clock, bool deviationKnown) = MeterReader.ParseClock("07EA0C0E07011E0000FF2E00");

        Assert.True(deviationKnown);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 22, 0, 0, TimeSpan.Zero), clock.ToUniversalTime());
    }

    // M-3: deviation 0x8000 is "not specified", as CosemDateTime reads it, not UTC. The clock keeps the meter's wall time
    // (the read event needs an instant) and says the deviation is unknown, so the reader can log it.
    [Fact]
    public void ParseClock_DeviationNotSpecifiedIsReportedUnknown()
    {
        (DateTimeOffset clock, bool deviationKnown) = MeterReader.ParseClock("07EA0C0E07011E0000800000");

        Assert.False(deviationKnown);
        Assert.Equal(new DateTime(2026, 12, 14, 1, 30, 0, DateTimeKind.Unspecified), clock.DateTime);
    }

    // With a zone the wall time has an offset, so the instant is known.
    [Fact]
    public void ParseClock_without_a_deviation_takes_the_zone()
    {
        (DateTimeOffset clock, bool deviationKnown) = MeterReader.ParseClock("07EA0C0E07011E0000800000", TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));

        Assert.True(deviationKnown);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 22, 0, 0, TimeSpan.Zero), clock.ToUniversalTime());
    }

    [Fact]
    public void ParseClock_with_a_deviation_ignores_the_zone()
    {
        (DateTimeOffset clock, _) = MeterReader.ParseClock("07EA0C0E07011E0000000000", TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));

        Assert.Equal(new DateTimeOffset(2026, 12, 14, 1, 30, 0, TimeSpan.Zero), clock);
    }

    // 2026-03-29 02:30 does not exist in Berlin: a meter that says so is still read.
    [Fact]
    public void ParseClock_takes_a_time_that_daylight_saving_skips()
    {
        (DateTimeOffset clock, bool deviationKnown) = MeterReader.ParseClock("07EA031D07021E0000800000", TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

        Assert.True(deviationKnown);
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 30, 0, TimeSpan.Zero), clock.ToUniversalTime());
    }
}
