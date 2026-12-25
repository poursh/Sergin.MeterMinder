using System.Diagnostics;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

public class DevicePresenceWriterTests
{
    private const uint Serial = 10_000_001;

    // Well under the renewal interval, so a write seen within it was not the interval's.
    private static readonly TimeSpan atOnce = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Writes_at_once_when_a_device_connects()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await UntilAsync(() => system.Presence.Renewals.Count == 1, atOnce);
        Assert.Empty(system.Presence.Last);

        await system.AddFleetAsync(1, Serial);

        await UntilAsync(() => system.Presence.Last.Count == 1, atOnce);
        ConnectedDevice device = Assert.Single(system.Presence.Last);
        Assert.Equal(system.Profiles.LinkOf(ConnectorAndFleet.NameOf(Serial))!.Value.ProfileId, device.ProfileId);
        Assert.InRange(device.ConnectedAtUtc, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow);
        Assert.Equal(ConnectorInstance.Name, system.Presence.Renewals[^1].Connector);
    }

    // A meter behind a gateway has no socket of its own.
    [Fact]
    public async Task Writes_a_gateway_and_none_of_its_meters()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();

        await system.AddGatewayAsync(2);

        await UntilAsync(() => system.Presence.Last.Count > 0, atOnce);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
        Assert.Equal(system.Profiles.LinkOf(ConnectorAndFleet.GatewayNameOf(1))!.Value.ProfileId, Assert.Single(system.Presence.Last).ProfileId);
    }

    [Fact]
    public async Task Leaves_out_a_device_that_hung_up()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, Serial);
        await UntilAsync(() => system.Presence.Last.Count == 1, atOnce);

        await system.StopFleetAsync(0);

        await UntilAsync(() => system.Presence.Last.Count == 0, DevicePresenceWriter.Renewal + atOnce);
    }

    [Fact]
    public async Task Clears_its_rows_on_stop()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, Serial);
        await UntilAsync(() => system.Presence.Last.Count == 1, atOnce);

        await system.StopConnectorAsync();

        Assert.Equal(ConnectorInstance.Name, system.Presence.Renewals[^1].Connector);
        Assert.Empty(system.Presence.Last);
    }

    [Fact]
    public async Task Survives_a_store_that_throws()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Presence.Throws = true;
        await system.AddFleetAsync(1, Serial, stateName: "one");
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
        await UntilAsync(() => system.Presence.Last.Count == 1, atOnce);

        system.Presence.Throws = false;
        await system.AddFleetAsync(1, Serial + 1, stateName: "two");

        await UntilAsync(() => system.Presence.Last.Count == 2, atOnce);
        system.Presence.Throws = true;
        await system.StopConnectorAsync();
    }

    [Fact]
    public async Task Store_that_hangs_holds_up_neither_the_listener_nor_the_stop()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Presence.Hangs = true;
        await system.AddFleetAsync(1, Serial);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);

        var stopping = Stopwatch.StartNew();
        await system.StopConnectorAsync();

        Assert.InRange(stopping.Elapsed, TimeSpan.Zero, DevicePresenceWriter.ClearLimit + TimeSpan.FromSeconds(5));
    }

    private static async Task UntilAsync(Func<bool> reached, TimeSpan timeout)
    {
        var waited = Stopwatch.StartNew();
        while (!reached())
        {
            Assert.True(waited.Elapsed < timeout, $"Not reached within {timeout}.");
            await Task.Delay(50);
        }
    }
}
