using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

public class OnlineDevicesTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

#pragma warning disable CA2000 // OnlineDevices owns the connections it hands out; the test only looks at them.
    [Fact]
    public async Task Closed_connection_is_not_in_ConnectedNames()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, firstSerial: 10_000_001, stateName: "one");
        await system.AddFleetAsync(1, firstSerial: 10_000_002, stateName: "two");
        string stopped = ConnectorAndFleet.NameOf(10_000_001);
        string kept = ConnectorAndFleet.NameOf(10_000_002);
        await system.WaitForAsync(online => online.ConnectedNames.Count == 2 && online.LastReadings.Count == 2, wait);
        Assert.True(system.OnlineDevices.TryGetConnected(stopped, out DeviceConnection? open, out DateTime openedAtUtc));
        Assert.NotNull(open);
        Assert.InRange(openedAtUtc, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow);

        await system.StopFleetAsync(0);

        await system.WaitForAsync(online => online.ConnectedNames.Count == 1, wait);
        Assert.Equal([kept], system.OnlineDevices.ConnectedNames);
        Assert.False(system.OnlineDevices.TryGetConnected(stopped, out DeviceConnection? closed, out _));
        Assert.Null(closed);
        Assert.True(system.OnlineDevices.TryGetConnected(kept, out _, out _));
    }
#pragma warning restore CA2000
}
