using ErrorOr;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The device standards' rules, with no database: what each accepts as a name and how each settles the system title.</summary>
public class DeviceStandardTests
{
    private const string Fid2Name = "SRG0010710000001";

    [Fact]
    public void Generic_AcceptsNonFid2Name()
        => Assert.False(DeviceStandards.Generic.ValidateName("meter-7").IsError);

    [Theory]
    [InlineData("")]
    [InlineData("aaaaaaaaaaaaaaaaa")]
    [InlineData("Zähler")]
    public void Generic_RefusesEmptyTooLongOrNonAscii(string name)
    {
        ErrorOr<LogicalDeviceName> result = DeviceStandards.Generic.ValidateName(name);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("LogicalDeviceName", result.FirstError.Code);
    }

    [Fact]
    public void Generic_NeverPrefills()
        => Assert.Null(DeviceStandards.Generic.NameFromDeviceId(Fid2Name));

    [Fact]
    public void Generic_TitleIsTheEnteredOne_AndRequired()
    {
        var entered = new SystemTitle([1, 2, 3, 4, 5, 6, 7, 8]);
        var name = new LogicalDeviceName("meter-7");

        ErrorOr<SystemTitle> kept = DeviceStandards.Generic.SystemTitleFor(name, entered);
        ErrorOr<SystemTitle> missing = DeviceStandards.Generic.SystemTitleFor(name, null);

        Assert.Equal(entered, kept.Value);
        Assert.True(missing.IsError);
        Assert.Equal("SystemTitle", missing.FirstError.Code);
    }

    [Theory]
    [InlineData("SRG2560710000001")]
    [InlineData("srg0010710000001")]
    public void Fid2_RefusesNonFid2Name(string name)
    {
        ErrorOr<LogicalDeviceName> result = DeviceStandards.Fid2.ValidateName(name);

        Assert.True(result.IsError);
        Assert.Equal("LogicalDeviceName", result.FirstError.Code);
    }

    [Fact]
    public void Fid2_DerivesTitle_IgnoringEntered()
    {
        var expected = new SystemTitle([0x53, 0x52, 0x47, 0x01, 0x70, 0x98, 0x96, 0x81]);

        ErrorOr<SystemTitle> title = DeviceStandards.Fid2.SystemTitleFor(
            new LogicalDeviceName(Fid2Name), new SystemTitle([9, 9, 9, 9, 9, 9, 9, 9]));

        Assert.Equal(expected, title.Value);
    }

    [Fact]
    public void Fid2_PrefillsValidName_Only()
    {
        Assert.Equal(new LogicalDeviceName(Fid2Name), DeviceStandards.Fid2.NameFromDeviceId(Fid2Name));
        Assert.Null(DeviceStandards.Fid2.NameFromDeviceId("MTR-1"));
    }

    [Fact]
    public void Codes_RoundTrip_AndUnknownCodeNamesIt()
    {
        foreach (DeviceStandardCode code in Enum.GetValues<DeviceStandardCode>())
        {
            Assert.Equal(code, DeviceStandardCodeText.Parse(DeviceStandardCodeText.Of(code)));
        }

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => DeviceStandardCodeText.Parse("foo"));
        Assert.Contains("'foo'", error.Message, StringComparison.Ordinal);
    }
}
