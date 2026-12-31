using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>The object lists the simulator's meters gave a loopback Connector, as comparison rows, an object once (a meter lists its current association under two names).</summary>
internal static class SimulatedObjectLists
{
    /// <summary>Starts a due Connector, plays <paramref name="count"/> meters and waits until each one's list is stored; the rows by serial.</summary>
    public static async Task<IReadOnlyList<CosemObjectRow[]>> ReadAsync(int count, Dictionary<string, string?>? simulator = null)
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.ObjectLists.DueFirmware = "1.0.0";
        await system.AddFleetAsync(count, simulator: simulator);
        await system.WaitForAsync(_ => system.ObjectLists.Stored.Count == count, TimeSpan.FromSeconds(30));

        var serialOfProfile = system.Profiles.Reads.ToDictionary(r => r.ProfileId, r => r.Reading.LogicalDeviceName);
        return
        [
            .. system.ObjectLists.Stored
                .OrderBy(s => serialOfProfile[s.ProfileId], StringComparer.Ordinal)
                .Select(s => RowsOf(s.ResultXml)),
        ];
    }

    private static CosemObjectRow[] RowsOf(string resultXml)
        => [.. CosemObjectListParser.Parse(resultXml).Value.Select(o => new CosemObjectRow(o.ClassId, o.Obis, o.Version)).DistinctBy(r => (r.ClassId, r.Obis))];
}
