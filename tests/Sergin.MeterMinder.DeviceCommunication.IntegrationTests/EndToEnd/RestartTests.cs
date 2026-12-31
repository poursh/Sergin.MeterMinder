using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

public class RestartTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    // Review Focus 5: frame counters continue from the state file, so the meters are read again without a replay.
    [Fact]
    public async Task SimulatorRestart_MetersAreReadAgain_WithoutReplayRejection()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(3);
        await system.WaitForAsync(online => online.LastReadings.Count == 3, wait);
        DateTimeOffset restartedAt = DateTimeOffset.UtcNow;

        await system.RestartFleetsAsync();

        await system.WaitForAsync(online => online.LastReadings.Count(r => r.ReadAtUtc > restartedAt) == 3, wait);
        Assert.Empty(system.OnlineDevices.Failures);
    }

    // Review Focus 4: a new Connector starts its counter above each meter's, read through the public client.
    [Fact]
    public async Task ConnectorRestart_MetersRedialAndAreReadAgain()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(3);
        await system.WaitForAsync(online => online.LastReadings.Count == 3, wait);

        await system.RestartConnectorAsync();

        await system.WaitForAsync(online => online.LastReadings.Count == 3, wait);
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal(3, system.OnlineDevices.OnlineCount);
    }
}
