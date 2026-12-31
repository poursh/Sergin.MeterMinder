using System.Text.Json;
using System.Xml.Linq;
using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

public sealed class CosemAccessSelectionTests
{
    private static readonly DateTime from = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime to = new(2025, 1, 2, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Range_builds_clock_restricted_structure()
    {
        (byte selector, string xml) = CosemAccessSelection.Build(CosemSelection.ByRange(from, to));

        Assert.Equal(1, selector);
        var s = XElement.Parse(xml);
        Assert.Equal("Structure", s.Name.LocalName);
        Assert.Equal("04", s.Attribute("Qty")!.Value);
        Assert.Equal(["0008", "0000010000FF", "02", "0000"], s.Elements().First().Elements().Select(e => e.Attribute("Value")!.Value));
        Assert.Equal(Convert.ToHexString(CosemDateTime.UtcNow(from).ToBytes()), s.Elements().ElementAt(1).Attribute("Value")!.Value);
        Assert.Equal(Convert.ToHexString(CosemDateTime.UtcNow(to).ToBytes()), s.Elements().ElementAt(2).Attribute("Value")!.Value);
        Assert.Equal("Array", s.Elements().Last().Name.LocalName);
        Assert.Equal("00", s.Elements().Last().Attribute("Qty")!.Value);
    }

    [Fact]
    public void Entry_builds_from_to_all_columns()
    {
        (byte selector, string xml) = CosemAccessSelection.Build(CosemSelection.ByEntry(95, 96));

        Assert.Equal(2, selector);
        var s = XElement.Parse(xml);
        Assert.Equal(["UInt32", "UInt32", "UInt16", "UInt16"], s.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(["0000005F", "00000060", "0001", "0000"], s.Elements().Select(e => e.Attribute("Value")!.Value));
    }

    [Fact]
    public void Read_round_trips_a_range()
    {
        (byte selector, string xml) = CosemAccessSelection.Build(CosemSelection.ByRange(from, to));

        CosemSelection? back = CosemAccessSelection.Read(selector, xml);

        Assert.NotNull(back);
        Assert.True(back.IsRange);
        Assert.Equal(from, back.FromUtc);
        Assert.Equal(to, back.ToUtc);
        Assert.Equal(DateTimeKind.Utc, back.FromUtc!.Value.Kind);
    }

    [Fact]
    public void Read_round_trips_an_entry_range()
    {
        (byte selector, string xml) = CosemAccessSelection.Build(CosemSelection.ByEntry(1, uint.MaxValue));

        CosemSelection? back = CosemAccessSelection.Read(selector, xml);

        Assert.Equal(CosemSelection.ByEntry(1, uint.MaxValue), back);
        Assert.False(back!.IsRange);
    }

    [Theory]
    [InlineData(1, "<Int8 Value=\"00\" />")]
    [InlineData(1, "not xml")]
    [InlineData(1, "<Structure Qty=\"04\"><A/><B/><C/><D/></Structure>")]
    [InlineData(2, "<Structure Qty=\"04\"><UInt32 Value=\"ZZ\"/><UInt32 Value=\"01\"/><UInt16 Value=\"0001\"/><UInt16 Value=\"0000\"/></Structure>")]
    [InlineData(3, "<Structure Qty=\"04\"><A/><B/><C/><D/></Structure>")]
    [InlineData(null, null)]
    [InlineData(1, null)]
    public void Read_returns_null_for_unreadable_input(int? selector, string? xml)
    {
        Assert.Null(CosemAccessSelection.Read((byte?)selector, xml));
    }

    private static readonly CosemMeterSelection meter = new(
        "64601013", new DateTime(2023, 4, 27, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2023, 4, 27, 10, 0, 0, DateTimeKind.Unspecified));

    // "Data Concentrator API with HES" V1.21, 5.2.8.1, without the wrapper header.
    [Fact]
    public void A_meter_query_is_the_vendors_example()
    {
        (byte selector, string xml) = CosemAccessSelection.Build(meter);
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "D", CosemOperation.Get, 7, "1-0:99.1.0.255", 2, null, selector, xml);

        string request = CosemRequestSender.BuildRequest(work, DateTime.UnixEpoch, "81");

        Assert.Equal(
            "C001810007010063" + "0100FF" + "0201" + "03" + "0204"
                + "0A083634363031303133" + "090C07E7041B0400000000" + "8000FF"
                + "0A083634363031303133" + "090C07E7041B040A000000" + "8000FF",
            Convert.ToHexString(new GXDLMSTranslator(TranslatorOutputType.SimpleXml) { Hex = true }.XmlToPdu(request)));
    }

    [Fact]
    public void Read_meter_round_trips()
    {
        (byte selector, string xml) = CosemAccessSelection.Build(meter);

        Assert.Equal(meter, CosemAccessSelection.ReadMeter(selector, xml));
        Assert.Equal(DateTimeKind.Unspecified, CosemAccessSelection.ReadMeter(selector, xml)!.From.Kind);
        Assert.Null(CosemAccessSelection.Read(selector, xml));
    }

    [Fact]
    public void Read_meter_of_another_selection_is_null()
    {
        (byte range, string rangeXml) = CosemAccessSelection.Build(CosemSelection.ByRange(from, to));
        (byte entry, string entryXml) = CosemAccessSelection.Build(CosemSelection.ByEntry(1, 2));

        Assert.Null(CosemAccessSelection.ReadMeter(range, rangeXml));
        Assert.Null(CosemAccessSelection.ReadMeter(entry, entryXml));
        Assert.Null(CosemAccessSelection.ReadMeter(CosemAccessSelection.Meter, rangeXml));
        Assert.Null(CosemAccessSelection.ReadMeter(CosemAccessSelection.Meter, "not xml"));
        Assert.Null(CosemAccessSelection.ReadMeter(null, null));
    }

    // A task command is stored as JSON: the DCU's own times stay as typed.
    [Fact]
    public void A_meter_query_keeps_its_times_through_json()
        => Assert.Equal(CosemAccessSelection.Build(meter), CosemAccessSelection.Build(JsonSerializer.Deserialize<CosemMeterSelection>(JsonSerializer.Serialize(meter))!));

    [Fact]
    public void To_xml_wraps_selector_and_parameters()
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByEntry(1, 2));

        var e = XElement.Parse(CosemAccessSelection.ToXml(selector, parameters));

        Assert.Equal("AccessSelection", e.Name.LocalName);
        Assert.Equal("02", e.Element("AccessSelector")!.Attribute("Value")!.Value);
        Assert.Equal("Structure", e.Element("AccessParameters")!.Elements().Single().Name.LocalName);
    }

    [Fact]
    public void In_zone_gives_the_range_in_local_time()
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByRange(from, to));
        var tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

        XElement[] parts = [.. XElement.Parse(CosemAccessSelection.InZone(selector, parameters, tehran)).Elements()];

        Assert.Equal(4, parts.Length);
        Assert.True(XNode.DeepEquals(XElement.Parse(parameters).Elements().First(), parts[0]));
        Assert.Equal(Convert.ToHexString(CosemDateTime.LocalAt(from, tehran).ToBytes()), parts[1].Attribute("Value")!.Value);
        Assert.Equal(Convert.ToHexString(CosemDateTime.LocalAt(to, tehran).ToBytes()), parts[2].Attribute("Value")!.Value);
        Assert.EndsWith("8000FF", parts[1].Attribute("Value")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void In_zone_leaves_other_selections_as_they_are()
    {
        var tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        (byte entry, string entryXml) = CosemAccessSelection.Build(CosemSelection.ByEntry(1, 2));
        (byte byMeter, string meterXml) = CosemAccessSelection.Build(meter);

        Assert.Equal(entryXml, CosemAccessSelection.InZone(entry, entryXml, tehran));
        Assert.Equal(meterXml, CosemAccessSelection.InZone(byMeter, meterXml, tehran));
        Assert.Equal("<Null />", CosemAccessSelection.InZone(CosemAccessSelection.Range, "<Null />", tehran));
    }
}
