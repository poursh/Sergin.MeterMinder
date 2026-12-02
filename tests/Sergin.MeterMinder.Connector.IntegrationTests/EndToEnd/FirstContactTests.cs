using System.Net;
using System.Net.Sockets;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.Hosts.Connector.Reading;

namespace Sergin.MeterMinder.Connector.IntegrationTests.EndToEnd;

public class FirstContactTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task FiveMeters_AreIdentifiedAndRead()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(5);

        await system.WaitForAsync(online => online.LastReadings.Count == 5, wait);

        IReadOnlyCollection<MeterReading> readings = system.OnlineMeters.LastReadings;
        Assert.Equal(5, readings.Select(r => r.LogicalDeviceName).Distinct().Count());
        Assert.All(readings, r => Assert.Equal(r.LogicalDeviceName[^8..], r.SerialNumber));
        Assert.All(readings, r => Assert.InRange(r.MeterClock, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.All(readings, r => Assert.True(r.EnergyWh >= 0));
        Assert.Equal(5, system.OnlineMeters.OnlineCount);
        Assert.Empty(system.OnlineMeters.Failures);
    }

    // Deciphering a push does not verify its authentication tag, so a meter with the wrong authentication key is
    // identified and then refused by the association it cannot complete. Its connection is kept.
    [Fact]
    public async Task MeterWithWrongAuthenticationKey_FailsAtTheRead_AndOthersAreRead()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(4);
        await system.AddFleetAsync(1, firstSerial: 20_000_001, authenticationKeyHex: TestKeys.OtherKeyHex, stateName: "wrong");

        await system.WaitForAsync(online => online.LastReadings.Count == 4 && online.Failures.Count == 1, wait);

        MeterFailure failure = Assert.Single(system.OnlineMeters.Failures);
        Assert.EndsWith("20000001", failure.LogicalDeviceName, StringComparison.Ordinal);
        Assert.Equal("associate-and-read", failure.Step);
        Assert.Equal(5, system.OnlineMeters.OnlineCount);
    }

    // Review Focus 1: on a first run the installation and connectivity pushes leave together.
    [Fact]
    public async Task BackToBackPushes_OnFirstRun_StillIdentifyAndRead()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(3, stateName: "fresh");

        await system.WaitForAsync(online => online.LastReadings.Count == 3, wait);

        Assert.Empty(system.OnlineMeters.Failures);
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

        Assert.Equal(1, system.OnlineMeters.OnlineCount);
    }
}
