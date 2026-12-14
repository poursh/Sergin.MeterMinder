using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The COSEM interface class table, with no database.</summary>
public class CosemClassTableTests
{
    [Fact]
    public void Every_class_starts_with_logical_name()
    {
        foreach (CosemInterfaceClass cls in CosemInterfaceClasses.All)
        {
            Assert.Equal(new CosemAttributeDefinition(1, "logical_name", "octet-string", true), cls.Attributes[0]);
        }
    }

    [Fact]
    public void Indexes_are_unique_and_ascending()
    {
        foreach (CosemInterfaceClass cls in CosemInterfaceClasses.All)
        {
            byte[] attributes = [.. cls.Attributes.Select(a => a.Index)];
            byte[] methods = [.. cls.Methods.Select(m => m.Index)];

            Assert.Equal(attributes.Distinct().Order(), attributes);
            Assert.Equal(methods.Distinct().Order(), methods);
        }
    }

    [Fact]
    public void Clock_has_nine_attributes_and_six_methods()
    {
        CosemInterfaceClass? clock = CosemInterfaceClasses.Find(8);

        Assert.NotNull(clock);
        Assert.Equal("clock", clock.Key);
        Assert.Equal(9, clock.Attributes.Count);
        Assert.Equal(6, clock.Methods.Count);
    }

    [Fact]
    public void Only_profile_buffer_needs_selective_access()
    {
        Assert.True(CosemInterfaceClasses.NeedsSelectiveAccess(7, 2));
        Assert.False(CosemInterfaceClasses.NeedsSelectiveAccess(7, 3));
        Assert.False(CosemInterfaceClasses.NeedsSelectiveAccess(3, 2));
        Assert.False(CosemInterfaceClasses.NeedsSelectiveAccess(99, 2));
        Assert.Single(CosemInterfaceClasses.All.SelectMany(c => c.Attributes), a => a.NeedsSelectiveAccess);
    }

    [Fact]
    public void Unknown_class_is_null() => Assert.Null(CosemInterfaceClasses.Find(9999));
}
