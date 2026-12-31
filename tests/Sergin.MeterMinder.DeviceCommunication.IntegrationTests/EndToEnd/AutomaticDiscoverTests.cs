using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using static Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>
/// The object list read right after the firmware, when the store says one is due (loopback, with the simulator): the answer
/// is stored whole, and a read that fails never undoes or hides what the first read recorded.
/// </summary>
public class AutomaticDiscoverTests
{
    private const ushort PduSize = 256;

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);
    private static readonly string meter = ConnectorAndFleet.NameOf(10_000_001);

    [Fact]
    public async Task Due_meter_is_discovered_after_its_firmware()
    {
        await using ConnectorAndFleet system = await StartDueAsync();
        await system.AddFleetAsync(1);

        await system.WaitForAsync(_ => system.ObjectLists.Stored.Count == 1, wait);

        (Guid profileId, string resultXml, DateTime connectedAtUtc, DateTime readAtUtc) = Assert.Single(system.ObjectLists.Stored);
        Assert.Equal(Assert.Single(system.Profiles.Firmwares).ProfileId, profileId);
        Assert.True(connectedAtUtc <= readAtUtc);
        IReadOnlyList<CosemDiscoveredObject> objects = CosemObjectListParser.Parse(resultXml).Value;
        Assert.True(objects.Count > 25);
        Assert.Contains(objects, o => o.ClassId == 15 && o.Obis == "0-0:40.0.0.255");
        Assert.Contains(objects, o => o.ClassId == 1 && o.Obis == "1-0:0.2.0.255");
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Empty(system.ObjectLists.Failures);
    }

    [Fact]
    public async Task Block_transfer_answer_is_stored_whole()
    {
        await using ConnectorAndFleet system = await StartDueAsync();
        await system.AddFleetAsync(1, maxPduSize: PduSize);
        await system.WaitForAsync(_ => system.ObjectLists.Stored.Count == 1, wait);
        string stored = Assert.Single(system.ObjectLists.Stored).ResultXml;

        // The object values alone are more bytes than one PDU carries, so the meter had to answer in several blocks.
        int bytes = XElement.Parse(stored).Descendants().Sum(e => e.Attribute("Value")?.Value.Length ?? 0) / 2;
        Assert.True(bytes > PduSize, $"The list is {bytes} bytes; it fits one {PduSize}-byte PDU.");

        // The operator's read of the same meter, in its own association, gives the same list.
        Guid id = system.Requests.Add(meter, CosemOperation.Get, 15, "0-0:40.0.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, wait);
        Assert.Equal(Status.Succeeded, row.Status);
        Assert.Equal(Describe(row.ResultXml!), Describe(stored));
    }

    [Fact]
    public async Task Not_due_sends_no_object_list_read()
    {
        await using ConnectorAndFleet system = await StartConnectorAsync();
        await system.AddFleetAsync(1);

        await system.WaitForAsync(_ => system.ObjectLists.DueAsked == 1, wait);

        Assert.Empty(system.ObjectLists.Stored);
        Assert.Empty(system.ObjectLists.Failures);
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal(1, system.OnlineDevices.OnlineCount);
    }

    [Fact]
    public async Task Refused_firmware_read_sends_no_object_list_read()
    {
        await using ConnectorAndFleet system = await StartDueAsync();
        await system.AddFleetAsync(1, simulator: new() { ["FirmwareVersion"] = string.Empty });

        await system.WaitForAsync(online => online.LastReadings.Count == 1 && online.Failures.Count == 1, wait);

        Assert.Equal("read-firmware", Assert.Single(system.OnlineDevices.Failures).Step);
        Assert.Equal(0, system.ObjectLists.DueAsked);
        Assert.Empty(system.ObjectLists.Stored);
        Assert.Empty(system.ObjectLists.Failures);
    }

    // Review Focus 1: a list the store refuses is recorded as a failed read, and everything the first read recorded stands.
    [Fact]
    public async Task Failed_read_is_recorded_and_the_first_read_stands()
    {
        await using ConnectorAndFleet system = await StartDueAsync();
        system.ObjectLists.StoreSucceeds = false;
        await system.AddFleetAsync(1);

        await system.WaitForAsync(online => online.Failures.Count == 1 && system.ObjectLists.Failures.Count == 1, wait);

        DeviceFailure failure = Assert.Single(system.OnlineDevices.Failures);
        Assert.Equal("discover-objects", failure.Step);
        Assert.Equal(meter, failure.LogicalDeviceName);
        Assert.Single(system.OnlineDevices.LastReadings);
        Assert.Single(system.Profiles.Reads);
        Assert.Equal("1.0.0", Assert.Single(system.Profiles.Firmwares).Raw);
        (Guid profileId, string firmware, _) = Assert.Single(system.ObjectLists.Failures);
        Assert.Equal(Assert.Single(system.Profiles.Reads).ProfileId, profileId);
        Assert.Equal("1.0.0", firmware);
        Assert.Empty(system.ObjectLists.Stored);
        Assert.Equal(1, system.OnlineDevices.OnlineCount);
    }

    // Review Focus 1, with the store failing mid-read: the simulator has no switch to hang up or refuse this read.
    [Fact]
    public async Task Store_that_throws_is_recorded_and_the_first_read_stands()
    {
        await using ConnectorAndFleet system = await StartDueAsync();
        system.ObjectLists.StoreThrows = true;
        await system.AddFleetAsync(1);

        await system.WaitForAsync(online => online.Failures.Count == 1 && system.ObjectLists.Failures.Count == 1, wait);

        Assert.Equal("discover-objects", Assert.Single(system.OnlineDevices.Failures).Step);
        Assert.Single(system.OnlineDevices.LastReadings);
        Assert.Single(system.Profiles.Reads);
        Assert.Equal("1.0.0", Assert.Single(system.Profiles.Firmwares).Raw);
        Assert.Equal("1.0.0", Assert.Single(system.ObjectLists.Failures).Firmware);
        Assert.Empty(system.ObjectLists.Stored);
        Assert.Equal(1, system.OnlineDevices.OnlineCount);
    }

    private static string[] Describe(string resultXml)
        => [.. CosemObjectListParser.Parse(resultXml).Value.Select(o =>
            $"{o.ClassId}/{o.Obis}/{o.Version} a[{string.Join(',', o.Attributes)}] m[{string.Join(',', o.Methods)}]")];

    private static async Task<ConnectorAndFleet> StartConnectorAsync()
        => await ConnectorAndFleet.StartConnectorAsync();

    private static async Task<ConnectorAndFleet> StartDueAsync()
    {
        ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.ObjectLists.DueFirmware = "1.0.0";
        return system;
    }
}
