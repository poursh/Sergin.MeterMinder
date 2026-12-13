using Sergin.Dlms.Connections;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

public class OnlineDevicesTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task Closed_connection_is_not_in_ConnectedNames()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, firstSerial: 10_000_001, stateName: "one");
        await system.AddFleetAsync(1, firstSerial: 10_000_002, stateName: "two");
        string stopped = ConnectorAndFleet.NameOf(10_000_001);
        string kept = ConnectorAndFleet.NameOf(10_000_002);
        await system.WaitForAsync(online => online.ConnectedNames.Count == 2 && online.LastReadings.Count == 2, wait);
        Assert.True(system.OnlineDevices.TryGetConnected(stopped, out DeviceConnection? open));
        Assert.NotNull(open);

        await system.StopFleetAsync(0);

        await system.WaitForAsync(online => online.ConnectedNames.Count == 1, wait);
        Assert.Equal([kept], system.OnlineDevices.ConnectedNames);
        Assert.False(system.OnlineDevices.TryGetConnected(stopped, out DeviceConnection? closed));
        Assert.Null(closed);
        Assert.True(system.OnlineDevices.TryGetConnected(kept, out _));
    }
}
