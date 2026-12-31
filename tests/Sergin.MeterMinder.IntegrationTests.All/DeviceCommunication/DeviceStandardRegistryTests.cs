using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

public class DeviceStandardRegistryTests
{
    [Fact]
    public void All_is_generic_then_by_code()
        => Assert.Equal(["generic", "alpha", "zeta"], CodesOf(DeviceStandardRegistry.FromTypes([typeof(Zeta), typeof(Alpha)])));

    [Fact]
    public void Abstract_and_unrelated_types_are_skipped()
        => Assert.Equal(["generic"], CodesOf(DeviceStandardRegistry.FromTypes([typeof(FakeStandard), typeof(IDeviceStandard), typeof(string)])));

    [Fact]
    public void The_domain_assembly_brings_generic_once()
        => Assert.Equal(["generic"], CodesOf(DeviceStandardRegistry.FromAssemblies([typeof(IDeviceStandard).Assembly])));

    [Fact]
    public void Duplicate_code_is_refused_naming_code_and_both_types()
    {
        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => DeviceStandardRegistry.FromTypes([typeof(Alpha), typeof(OtherAlpha)]));

        Assert.Contains("'alpha'", failure.Message, StringComparison.Ordinal);
        Assert.Contains(typeof(Alpha).FullName!, failure.Message, StringComparison.Ordinal);
        Assert.Contains(typeof(OtherAlpha).FullName!, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_of_generic_is_refused()
    {
        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(
            () => DeviceStandardRegistry.FromTypes([typeof(SecondGeneric)]));

        Assert.Contains("'generic'", failure.Message, StringComparison.Ordinal);
        Assert.Contains(typeof(SecondGeneric).FullName!, failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(NeedsAnArgument))]
    [InlineData(typeof(BadlyFormedCode))]
    public void Standard_that_cannot_be_created_is_refused_naming_it(Type type)
    {
        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => DeviceStandardRegistry.FromTypes([type]));

        Assert.Contains(type.FullName!, failure.Message, StringComparison.Ordinal);
        Assert.NotNull(failure.InnerException);
    }

    [Fact]
    public void Unknown_code_throws_naming_it_and_is_never_generic()
    {
        var unknown = new DeviceStandardCode("nope");
        DeviceStandardRegistry standards = TestStandards.Registry;

        Assert.Contains("'nope'", Assert.Throws<InvalidOperationException>(() => standards.Get(unknown)).Message, StringComparison.Ordinal);
        Assert.Contains("'nope'", Assert.Throws<InvalidOperationException>(() => standards.GetOrGeneric(unknown)).Message, StringComparison.Ordinal);
        Assert.False(standards.TryGet(unknown, out IDeviceStandard? found));
        Assert.Null(found);
    }

    [Fact]
    public void No_code_is_generic()
        => Assert.Same(DeviceStandardRegistry.Generic, TestStandards.Registry.GetOrGeneric(null));

    [Fact]
    public void Only_goldcard_signs_in_with_a_password()
        => Assert.Equal(["goldcard-dcu"], TestStandards.Registry.CodesSigningInWith(DeviceSignIn.Password));

    // Its catalog is written for a gateway, so nothing of it is cut.
    [Fact]
    public void A_gateways_only_standard_keeps_its_whole_catalog()
    {
        DeviceStandardRegistry standards = TestStandards.Registry;
        IDeviceStandard goldcard = standards.Get(GoldcardDcuStandard.StandardCode);

        Assert.Contains(goldcard.Objects.Objects, item => item.ClassId != ClockCosem.ClassId);
        Assert.Equal(goldcard.Catalog.Entries, standards.CatalogOf(goldcard.Code, DeviceKind.Gateway).Entries);
        Assert.Equal(goldcard.Objects.Objects, standards.ObjectsOf(goldcard.Code, DeviceKind.Gateway).Objects);
    }

    [Fact]
    public void A_fid2_gateway_keeps_its_clock_only()
    {
        IReadOnlyList<CosemCatalogEntry> entries = TestStandards.Registry.CatalogOf(Fid2Standard.StandardCode, DeviceKind.Gateway).Entries;

        Assert.NotEmpty(entries);
        Assert.All(entries, entry => Assert.Equal(ClockCosem.ClassId, entry.ClassId));
    }

    private static IEnumerable<string> CodesOf(DeviceStandardRegistry standards) => standards.All.Select(standard => standard.Code.Value);

    private abstract class FakeStandard(string code) : IDeviceStandard
    {
        public DeviceStandardCode Code { get; } = new(code);

        public string NameKey => DeviceStandardRegistry.Generic.NameKey;

        public string? DescriptionKey => null;

        public string? LogicalNameHintKey => null;

        public CosemCatalog Catalog => CosemCatalog.Empty;

        public CosemObjectList Objects => CosemObjectList.Empty;

        public string FirmwareObis => DeviceStandardRegistry.Generic.FirmwareObis;

        public DeviceSignIn SignIn => DeviceSignIn.Keys;

        public bool ForGatewaysOnly => false;

        public bool DerivesSystemTitle => false;

        public ErrorOr<LogicalDeviceName> ValidateName(string value) => DeviceStandardRegistry.Generic.ValidateName(value);

        public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered)
            => DeviceStandardRegistry.Generic.SystemTitleFor(name, entered);

        public LogicalDeviceName? NameFromDeviceId(string deviceIdText) => null;
    }

    private sealed class Alpha() : FakeStandard("alpha");

    private sealed class OtherAlpha() : FakeStandard("alpha");

    private sealed class Zeta() : FakeStandard("zeta");

    private sealed class SecondGeneric() : FakeStandard("generic");

    private sealed class BadlyFormedCode() : FakeStandard("Not A Code");

    private sealed class NeedsAnArgument(string code) : FakeStandard(code);
}
