using System.Xml.Linq;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Cosem;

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

    [Fact]
    public void To_xml_wraps_selector_and_parameters()
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByEntry(1, 2));

        var e = XElement.Parse(CosemAccessSelection.ToXml(selector, parameters));

        Assert.Equal("AccessSelection", e.Name.LocalName);
        Assert.Equal("02", e.Element("AccessSelector")!.Attribute("Value")!.Value);
        Assert.Equal("Structure", e.Element("AccessParameters")!.Elements().Single().Name.LocalName);
    }
}
