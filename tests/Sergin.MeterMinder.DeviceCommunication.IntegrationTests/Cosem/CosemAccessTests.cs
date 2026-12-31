using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

public sealed class CosemAccessTests
{
    private const string AssociationObis = "0-0:40.0.0.255";

    [Theory]
    [InlineData(2, 0, false)]
    [InlineData(2, 1, true)]
    [InlineData(2, 2, false)]
    [InlineData(2, 3, true)]
    [InlineData(2, 4, true)]
    [InlineData(2, 5, false)]
    [InlineData(2, 6, true)]
    [InlineData(3, 0, false)]
    [InlineData(3, 1, true)]
    [InlineData(3, 2, false)]
    [InlineData(3, 5, true)]
    [InlineData(3, 7, true)]
    public void Can_read_follows_association_version(byte version, byte mode, bool expected) =>
        Assert.Equal(expected, CosemAccess.CanRead(version, mode));

    [Fact]
    public void Version_of_reads_own_association_entry()
    {
        CosemDiscoveredObject[] objects =
        [
            new(8, 0, "0-0:1.0.0.255", [], []),
            new(15, 3, AssociationObis, [], []),
        ];

        Assert.Equal(3, CosemAccess.VersionOf(objects));
    }

    [Fact]
    public void Version_of_is_zero_without_association_entry()
    {
        CosemDiscoveredObject[] objects = [new(8, 2, "0-0:1.0.0.255", [], [])];

        Assert.Equal(0, CosemAccess.VersionOf(objects));
    }

    [Fact]
    public void Fallback_lists_attributes_one_to_n()
    {
        CosemInterfaceClass c = CosemInterfaceClasses.Fallback(9999, 4);

        Assert.Equal("unknown", c.Key);
        Assert.Equal([1, 2, 3, 4], c.Attributes.Select(a => (int)a.Index));
        Assert.All(c.Attributes, a => Assert.Equal(string.Empty, a.Name));
        Assert.Empty(c.Methods);
    }

    [Fact]
    public void Fallback_without_rights_is_attribute_two()
    {
        CosemInterfaceClass c = CosemInterfaceClasses.Fallback(9999, 0);

        Assert.Equal(2, Assert.Single(c.Attributes).Index);
    }
}
