using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using static Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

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

    // It is at UTC+03:30 and takes the date and time as its own, whatever deviation comes with them.
    [Fact]
    public async Task It_takes_a_time_sent_in_utc_as_its_own_local_time()
    {
        await using ConnectorAndFleet system = await StartAsync();

        Assert.Equal(Status.Succeeded, (await SetToHesTimeAsync(system)).Status);

        Assert.Equal(-210, Math.Round((await ClockAsync(system) - DateTime.UtcNow).TotalMinutes));
    }

    // The zone is set while the meter is connected, as an operator who saw the wrong time does.
    [Fact]
    public async Task With_a_time_zone_on_its_connection_profile_its_clock_is_right()
    {
        await using ConnectorAndFleet system = await StartAsync();
        await SetToHesTimeAsync(system);
        system.Profiles.SetClockTimeZone(Meter, "Asia/Tehran");

        Assert.Equal(Status.Succeeded, (await SetToHesTimeAsync(system)).Status);

        Assert.InRange(await ClockAsync(system), DateTime.UtcNow.AddSeconds(-10), DateTime.UtcNow.AddSeconds(10));
    }

    [Fact]
    public async Task By_date_returns_the_rows_asked_for_only_with_the_time_zone()
    {
        await using ConnectorAndFleet system = await StartAsync();
        // 10:00 of the meter's yesterday, which its load profile holds.
        var from = DateTime.SpecifyKind(DateTime.UtcNow.AddMinutes(210).Date.AddDays(-1).AddHours(10).AddMinutes(-210), DateTimeKind.Utc);
        var range = CosemSelection.ByRange(from, from.AddHours(1));

        DateTime[] without = await TimesAsync(system, range);
        system.Profiles.SetClockTimeZone(Meter, "Asia/Tehran");
        DateTime[] with = await TimesAsync(system, range);

        Assert.Equal(from.AddMinutes(-210), without[0]);
        Assert.Equal([from, from.AddMinutes(15), from.AddMinutes(30), from.AddMinutes(45), from.AddMinutes(60)], with);
    }

    // Never UTC in its place: that is the wrong time this setting is for.
    [Fact]
    public async Task A_time_zone_the_connector_does_not_know_sends_no_time()
    {
        await using ConnectorAndFleet system = await StartAsync();
        DateTime before = await ClockAsync(system);
        system.Profiles.SetClockTimeZone(Meter, "No/Where");

        RowState set = await SetToHesTimeAsync(system);
        RowState range = await ReadBufferAsync(system, LoadProfile, LastDays());
        RowState noTime = await SendAsync(system, CosemOperation.Get, 70, DisconnectControl, 2);

        Assert.All([set, range], row => Assert.Equal((Status.Failed, DeviceProfileTexts.RequestNotSent.Default), (row.Status, row.Error)));
        Assert.Equal(Status.Succeeded, noTime.Status);
        Assert.InRange(await ClockAsync(system), before, before.AddMinutes(1));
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

    private static Task<RowState> SetToHesTimeAsync(ConnectorAndFleet system) =>
        SendAsync(system, CosemOperation.Set, 8, "0-0:1.0.0.255", 2, CosemData.HesTimeNowMarker);

    // In UTC, by the deviation the meter reports.
    private static async Task<DateTime> ClockAsync(ConnectorAndFleet system) =>
        Time(XElement.Parse(await GetAsync(system, 8, "0-0:1.0.0.255", 2)));

    private static async Task<DateTime[]> TimesAsync(ConnectorAndFleet system, CosemSelection range)
    {
        var sent = XElement.Parse((await ReadBufferAsync(system, LoadProfile, range)).ResultXml!);
        var layout = CosemProfileLayout.Read(await GetAsync(system, 7, LoadProfile, 3), await GetAsync(system, 7, LoadProfile, 4));

        return [.. CosemProfileRows.Rebuild(sent, layout).Buffer.Elements().Select(row => Time(row.Elements().First()))];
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
