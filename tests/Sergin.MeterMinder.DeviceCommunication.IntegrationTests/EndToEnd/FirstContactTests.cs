using System.Net;
using System.Net.Sockets;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

public class FirstContactTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task FiveMeters_AreIdentifiedAndRead()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(5);

        await system.WaitForAsync(online => online.LastReadings.Count == 5, wait);

        IReadOnlyCollection<DeviceReading> readings = system.OnlineDevices.LastReadings;
        Assert.Equal(5, readings.Select(r => r.LogicalDeviceName).Distinct().Count());
        Assert.All(readings, r => Assert.Equal(r.LogicalDeviceName[^8..], r.SerialNumber));
        Assert.All(readings, r => Assert.InRange(r.MeterClock, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.All(readings, r => Assert.True(r.EnergyWh >= 0));
        Assert.Equal(5, system.OnlineDevices.OnlineCount);
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal(5, system.Profiles.Reads.Select(r => r.ProfileId).Distinct().Count());
    }

    // The production default. Every other loopback test runs with the Goldcard listener on.
    [Fact]
    public async Task Meter_is_read_with_the_goldcard_listener_off()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(new() { ["Sergin:Connector:Goldcard:Enabled"] = null });
        await system.AddFleetAsync(1);

        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 1, wait);

        Assert.Equal(ConnectorAndFleet.NameOf(10_000_001), Assert.Single(system.OnlineDevices.LastReadings).LogicalDeviceName);
        Assert.Empty(system.OnlineDevices.Failures);
        using var dcu = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(() => dcu.ConnectAsync(IPAddress.Loopback, system.GoldcardPort));
    }

    // The push is authenticated, so a meter with the wrong authentication key is refused at identification.
    [Fact]
    public async Task MeterWithWrongAuthenticationKey_IsRefusedAtIdentification_AndOthersAreRead()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(4);
        await system.AddFleetAsync(1, firstSerial: 20_000_001, authenticationKeyHex: TestKeys.OtherKeyHex, stateName: "wrong");

        await system.WaitForAsync(online => online.LastReadings.Count == 4, wait);
        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.Equal(4, system.OnlineDevices.OnlineCount);
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.DoesNotContain(system.OnlineDevices.LastReadings, r => r.LogicalDeviceName.EndsWith("20000001", StringComparison.Ordinal));
    }

    // A meter that hangs up is no longer online.
    [Fact]
    public async Task DisconnectedMeters_AreNoLongerOnline()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(2);
        await system.WaitForAsync(online => online.OnlineCount == 2 && online.LastReadings.Count == 2, wait);

        await system.StopFleetsAsync();

        await system.WaitForAsync(online => online.OnlineCount == 0, TimeSpan.FromSeconds(5));
    }

    // Review Focus 1: on a first run the installation and connectivity pushes leave together.
    [Fact]
    public async Task BackToBackPushes_OnFirstRun_StillIdentifyAndRead()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(3, stateName: "fresh");

        await system.WaitForAsync(online => online.LastReadings.Count == 3, wait);

        Assert.Empty(system.OnlineDevices.Failures);
    }

    // Review Focus 2.
    [Fact]
    public async Task SilentConnection_IsClosedAfterTheTimeout_AndOthersStillServed()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(new() { ["Sergin:Connector:IdentificationTimeoutSeconds"] = "1" });
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, system.Port);

        int read = await silent.GetStream().ReadAsync(new byte[16]).AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, read);
        await system.AddFleetAsync(1);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
    }

    // Review Focus 3.
    [Fact]
    public async Task IdleConnection_OutlivesTheReceiveTimeout()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(new() { ["Sergin:Connector:ReceiveTimeoutSeconds"] = "1" });
        await system.AddFleetAsync(1);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);

        await Task.Delay(TimeSpan.FromSeconds(5));

        Assert.Equal(1, system.OnlineDevices.OnlineCount);
    }
}
