using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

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

    [Theory]
    [InlineData(17, 0, 2, 1)]
    [InlineData(40, 0, 7, 1)]
    [InlineData(41, 0, 6, 0)]
    [InlineData(42, 0, 10, 3)]
    [InlineData(64, 0, 5, 2)]
    [InlineData(64, 1, 6, 8)]
    public void A_class_that_differs_by_version_is_found_by_its_version(int classId, int version, int attributes, int methods)
    {
        CosemInterfaceClass? found = CosemInterfaceClasses.Find((ushort)classId, (byte)version);

        Assert.NotNull(found);
        Assert.Equal(attributes, found.Attributes.Count);
        Assert.Equal(methods, found.Methods.Count);
    }

    // A later version moves or adds attributes, so the names of an older one would be wrong.
    [Theory]
    [InlineData(40, 2)]
    [InlineData(64, 2)]
    public void A_version_the_table_does_not_list_is_null(int classId, int version) =>
        Assert.Null(CosemInterfaceClasses.Find((ushort)classId, (byte)version));

    // The FID2 list has version 1 of the disconnect control, the Blue Book version 0.
    [Theory]
    [InlineData(7, 1)]
    [InlineData(70, 1)]
    public void A_class_listed_without_a_version_is_found_by_any(int classId, int version) =>
        Assert.Same(CosemInterfaceClasses.Find((ushort)classId), CosemInterfaceClasses.Find((ushort)classId, (byte)version));

    [Fact]
    public void Every_class_and_method_has_a_text()
    {
        foreach (CosemInterfaceClass cls in CosemInterfaceClasses.All)
        {
            Assert.NotNull(CosemUiTexts.ClassName(cls.ClassId));
            Assert.All(cls.Methods, method => Assert.NotNull(CosemUiTexts.MethodHelp(cls.ClassId, method.Index)));
        }
    }

    [Theory]
    [InlineData(57, "Ah")]
    [InlineData(60, "Wh/m³")]
    [InlineData(61, "J/m³")]
    [InlineData(62, "mol%")]
    [InlineData(63, "g/m³")]
    [InlineData(64, "Pa·s")]
    [InlineData(65, "J/kg")]
    [InlineData(70, "dBm")]
    [InlineData(71, "dBµV")]
    [InlineData(72, "dB")]
    [InlineData(254, "254")]
    public void Unit_codes_have_their_symbol(int code, string symbol) => Assert.Equal(symbol, CosemUnits.Name(code));

    [Fact]
    public void Unknown_class_is_null() => Assert.Null(CosemInterfaceClasses.Find(9999));
}
