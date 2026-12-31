using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

public sealed class CosemObjectListParserTests
{
    private const string Clock = """
        <Array Qty="01"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
        <Structure Qty="02"><Array Qty="02"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure>
        <Structure Qty="02"><Int8 Value="02" /><Enum Value="03" /></Structure></Array><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure></Array></Structure></Structure></Array>
        """;

    [Fact]
    public void Parses_object_with_access_rights()
    {
        IReadOnlyList<CosemDiscoveredObject> objects = CosemObjectListParser.Parse(Clock).Value;

        CosemDiscoveredObject only = Assert.Single(objects);
        Assert.Equal(8, only.ClassId);
        Assert.Equal(0, only.Version);
        Assert.Equal("0-0:1.0.0.255", only.Obis);
        Assert.Equal([new CosemAccessItem(1, 1), new CosemAccessItem(2, 3)], only.Attributes);
        Assert.Equal([new CosemAccessItem(1, 1)], only.Methods);
    }

    // A selector list that cannot be read counts as not given: it must not cost the whole object list.
    [Theory]
    [InlineData("<Array Qty=\"01\"><Int8 Value=\"01\" /></Array>", new byte[] { 1 })]
    [InlineData("<Array Qty=\"02\"><Int8 Value=\"01\" /><Int8 Value=\"02\" /></Array>", new byte[] { 1, 2 })]
    [InlineData("<None />", null)]
    [InlineData("<Array Qty=\"00\" />", null)]
    [InlineData("<Array Qty=\"01\"><Int8 /></Array>", null)]
    [InlineData("<Array Qty=\"01\"><OctetString Value=\"0102\" /></Array>", null)]
    public void Keeps_the_selectors_of_an_attribute(string selectors, byte[]? expected)
    {
        string xml = $"""
            <Array Qty="01"><Structure Qty="04"><UInt16 Value="0003" /><UInt8 Value="00" /><OctetString Value="0100010800FF" />
            <Structure Qty="02"><Array Qty="01"><Structure Qty="03"><Int8 Value="02" /><Enum Value="01" />{selectors}</Structure></Array>
            <Array Qty="00" /></Structure></Structure></Array>
            """;

        CosemDiscoveredObject only = Assert.Single(CosemObjectListParser.Parse(xml).Value);

        Assert.Equal([new CosemAccessItem(2, 1, expected)], only.Attributes);
        Assert.Empty(only.Methods);
    }

    [Theory]
    [InlineData("true", 1)]
    [InlineData("false", 0)]
    public void Boolean_method_mode_becomes_zero_or_one(string value, int mode)
    {
        string xml = $"""
            <Array Qty="01"><Structure Qty="04"><UInt16 Value="0003" /><UInt8 Value="00" /><OctetString Value="0100010800FF" />
            <Structure Qty="02"><Array Qty="00" /><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Boolean Value="{value}" /></Structure></Array></Structure></Structure></Array>
            """;

        CosemDiscoveredObject only = Assert.Single(CosemObjectListParser.Parse(xml).Value);

        Assert.Equal([new CosemAccessItem(1, (byte)mode)], only.Methods);
    }

    [Theory]
    [InlineData("<Structure Qty=\"00\" />")]
    [InlineData("<Array Qty=\"01\"><UInt8 Value=\"00\" /></Array>")]
    [InlineData("not xml")]
    public void Malformed_list_is_an_error(string xml)
    {
        Assert.True(CosemObjectListParser.Parse(xml).IsError);
    }

    [Fact]
    public void Empty_array_is_empty_list()
    {
        ErrorOr<IReadOnlyList<CosemDiscoveredObject>> result = CosemObjectListParser.Parse("<Array Qty=\"00\" />");

        Assert.False(result.IsError);
        Assert.Empty(result.Value);
    }

    [Theory]
    [InlineData(15, "0-0:40.0.0.255", 2, true)]
    [InlineData(15, "0.0.40.0.0.255", 2, true)]
    [InlineData(15, "0-0:40.0.0.255", 3, false)]
    [InlineData(8, "0-0:40.0.0.255", 2, false)]
    [InlineData(15, "garbage", 2, false)]
    public void Address_matches_association_object_list(int classId, string obis, int index, bool expected)
    {
        Assert.Equal(expected, CosemObjectListAddress.Matches((ushort)classId, obis, (byte)index));
    }
}
