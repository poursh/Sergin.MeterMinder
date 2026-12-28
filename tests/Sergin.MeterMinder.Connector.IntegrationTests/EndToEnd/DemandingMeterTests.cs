using System.Xml.Linq;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using static Sergin.MeterMinder.Connector.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.Connector.IntegrationTests.EndToEnd;

/// <summary>
/// <c>Simulator:DemandingShare</c>: meters that use the freedom the standards give them. They take by-range access only, leave out
/// of the load profile what follows from the row before, and a remote reconnect only arms them.
/// </summary>
public sealed class DemandingMeterTests
{
    private const string LoadProfile = "1-0:99.1.0.255";
    private const string EventLog = "0-0:99.98.0.255";
    private const string DisconnectControl = "0-0:96.3.10.255";

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    private static readonly string Meter = ConnectorAndFleet.NameOf(10_000_001);

    [Fact]
    public async Task Its_buffers_list_and_take_by_range_only()
    {
        await using ConnectorAndFleet system = await StartAsync();

        Assert.All(await BufferSelectorsAsync(system, Meter), selectors => Assert.Equal([1], selectors));
        foreach (string obis in new[] { LoadProfile, EventLog })
        {
            RowState byEntry = await ReadBufferAsync(system, obis, CosemSelection.ByEntry(1, 2));
            RowState byRange = await ReadBufferAsync(system, obis, LastDays());

            Assert.Equal((Status.Failed, "AccessViolated"), (byEntry.Status, byEntry.ResultCode));
            Assert.Equal(Status.Succeeded, byRange.Status);
        }
    }

    [Fact]
    public async Task Its_load_profile_comes_compressed_and_is_rebuilt_whole()
    {
        await using ConnectorAndFleet system = await StartAsync();

        var sent = XElement.Parse((await ReadBufferAsync(system, LoadProfile, LastDays())).ResultXml!);
        var layout = CosemProfileLayout.Read(await GetAsync(system, 7, LoadProfile, 3), await GetAsync(system, 7, LoadProfile, 4));
        var rows = CosemProfileRows.Rebuild(sent, layout);

        // The first row is whole; after it neither the time nor the exported energy, always 0, is sent.
        XElement[] sentRows = [.. sent.Elements()];
        Assert.Equal(96, sentRows.Length);
        Assert.DoesNotContain(sentRows[0].Elements(), IsLeftOut);
        Assert.All(sentRows[1..], row => Assert.True(IsLeftOut(row.Elements().First()) && IsLeftOut(row.Elements().Last())));

        Assert.Equal(0, rows.TimesWithoutLayout);
        Assert.DoesNotContain(rows.Buffer.Descendants(), IsLeftOut);
        DateTime[] times = [.. rows.Buffer.Elements().Select(row => Time(row.Elements().First()))];
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.Equal(TimeSpan.FromMinutes(15), pair.Second - pair.First));
    }

    // A row captured by hand is not one period after the last, so its time must be sent.
    [Fact]
    public async Task A_row_off_the_period_keeps_its_time()
    {
        await using ConnectorAndFleet system = await StartAsync();

        await SendAsync(system, CosemOperation.Action, 7, LoadProfile, 2, CosemData.Integer(0));
        var sent = XElement.Parse((await ReadBufferAsync(system, LoadProfile, LastDays())).ResultXml!);

        Assert.Equal(97, sent.Elements().Count());
        Assert.False(IsLeftOut(sent.Elements().Last().Elements().First()));
    }

    [Fact]
    public async Task A_reconnect_only_arms_it()
    {
        await using ConnectorAndFleet system = await StartAsync();

        RowState whileConnected = await SendAsync(system, CosemOperation.Action, 70, DisconnectControl, 2, CosemData.Integer(0));
        (string Output, string Control) connected = await SupplyAsync(system);
        await SendAsync(system, CosemOperation.Action, 70, DisconnectControl, 1, CosemData.Integer(0));
        (string Output, string Control) disconnected = await SupplyAsync(system);
        RowState reconnect = await SendAsync(system, CosemOperation.Action, 70, DisconnectControl, 2, CosemData.Integer(0));
        (string Output, string Control) armed = await SupplyAsync(system);

        Assert.All([whileConnected, reconnect], row => Assert.Equal((Status.Succeeded, null), (row.Status, row.ResultCode)));
        Assert.Equal([("true", "01"), ("false", "00"), ("false", "02")], [connected, disconnected, armed]);
        Assert.Equal("01", Value(await GetAsync(system, 70, DisconnectControl, 4)));
    }

    // The mismatching meters come first, so that a meter shows one thing at a time.
    [Fact]
    public async Task The_share_starts_after_the_mismatching_meters()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(4, simulator: new() { ["MismatchShare"] = "0.25", ["DemandingShare"] = "0.25" });
        await system.WaitForAsync(online => online.LastReadings.Count == 4, Wait);

        var demanding = new List<bool>();
        for (uint serial = 10_000_001; serial <= 10_000_004; serial++)
        {
            demanding.Add((await BufferSelectorsAsync(system, ConnectorAndFleet.NameOf(serial)))[0].Count == 1);
        }

        Assert.Equal([false, true, false, false], demanding);
    }

    private static async Task<ConnectorAndFleet> StartAsync()
    {
        ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, simulator: new() { ["DemandingShare"] = "1" });
        await system.WaitForAsync(online => online.LastReadings.Count == 1, Wait);

        return system;
    }

    private static CosemSelection LastDays() => CosemSelection.ByRange(DateTime.UtcNow.Date.AddDays(-2), DateTime.UtcNow.Date.AddDays(2));

    private static async Task<IReadOnlyList<IReadOnlyList<byte>>> BufferSelectorsAsync(ConnectorAndFleet system, string meter)
    {
        Guid id = system.Requests.Add(meter, CosemOperation.Get, 15, "0-0:40.0.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);
        IReadOnlyList<CosemDiscoveredObject> objects = CosemObjectListParser.Parse(row.ResultXml!).Value;

        return [.. objects.Where(item => item.ClassId == 7).Select(item => item.Attributes.Single(access => access.Index == 2).Selectors!)];
    }

    private static async Task<RowState> ReadBufferAsync(ConnectorAndFleet system, string obis, CosemSelection selection)
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(selection);
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 7, obis, 2, accessSelector: selector, accessXml: parameters);

        return await system.Requests.WaitForFinalAsync(id, Wait);
    }

    private static async Task<(string Output, string Control)> SupplyAsync(ConnectorAndFleet system) =>
        (Value(await GetAsync(system, 70, DisconnectControl, 2)), Value(await GetAsync(system, 70, DisconnectControl, 3)));

    private static async Task<string> GetAsync(ConnectorAndFleet system, ushort classId, string obis, byte index)
    {
        RowState row = await SendAsync(system, CosemOperation.Get, classId, obis, index);
        Assert.Equal(Status.Succeeded, row.Status);

        return row.ResultXml!;
    }

    private static async Task<RowState> SendAsync(
        ConnectorAndFleet system, CosemOperation operation, ushort classId, string obis, byte index, string? value = null) =>
        await system.Requests.WaitForFinalAsync(system.Requests.Add(Meter, operation, classId, obis, index, value), Wait);

    private static bool IsLeftOut(XElement cell) => cell.Name.LocalName == "None";

    private static string Value(string xml) => XElement.Parse(xml).Attribute("Value")!.Value;

    private static DateTime Time(XElement cell) =>
        CosemDateTime.FromBytes(Convert.FromHexString(cell.Attribute("Value")!.Value)).Value.ToUtc()!.Value;
}
