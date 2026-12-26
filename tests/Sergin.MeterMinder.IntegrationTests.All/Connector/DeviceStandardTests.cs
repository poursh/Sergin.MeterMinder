using System.Text.Json;
using ErrorOr;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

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
    public void Goldcard_code_round_trips_as_text()
    {
        Assert.Equal("goldcard-dcu", DeviceStandardCode.GoldcardDcu.Value);
        Assert.Equal(DeviceStandardCode.GoldcardDcu, DeviceStandards.Get(DeviceStandardCode.GoldcardDcu).Code);
    }

    [Fact]
    public void Goldcard_catalog_is_the_clock_only()
    {
        IDeviceStandard goldcard = DeviceStandards.Get(DeviceStandardCode.GoldcardDcu);

        Assert.Equal(
            ["clock.time.get", "clock.time.set-now", "clock.time.set", "clock.time-zone.set"],
            goldcard.Catalog.Entries.Select(entry => entry.Key));
        CosemObjectDefinition clock = Assert.Single(goldcard.Objects.Objects);
        Assert.Equal("clock", clock.Key);
    }

    [Fact]
    public void Goldcard_signs_in_by_password_for_gateways_only_and_reads_its_own_firmware_code()
    {
        IDeviceStandard goldcard = DeviceStandards.Get(DeviceStandardCode.GoldcardDcu);

        Assert.Equal(DeviceSignIn.Password, goldcard.SignIn);
        Assert.True(goldcard.ForGatewaysOnly);
        Assert.Equal("0-0:96.1.9.255", goldcard.FirmwareObis);
        Assert.False(goldcard.DerivesSystemTitle);
        Assert.Null(goldcard.NameFromDeviceId(Fid2Name));

        Assert.All([DeviceStandards.Generic, DeviceStandards.Fid2], standard =>
        {
            Assert.Equal(DeviceSignIn.Keys, standard.SignIn);
            Assert.False(standard.ForGatewaysOnly);
        });
    }

    [Theory]
    [InlineData("GCED90000005", true)]
    [InlineData("aaaaaaaaaaaaaaaa", true)]
    [InlineData("", false)]
    [InlineData("aaaaaaaaaaaaaaaaa", false)]
    [InlineData("Zähler", false)]
    public void Goldcard_names_are_1_to_16_printable_ascii(string name, bool valid)
        => Assert.Equal(!valid, DeviceStandards.Get(DeviceStandardCode.GoldcardDcu).ValidateName(name).IsError);

    [Theory]
    [InlineData("fid2")]
    [InlineData("goldcard-dcu")]
    public void Code_is_its_text(string text)
    {
        var code = new DeviceStandardCode(text);

        Assert.Equal(text, code.Value);
        Assert.Equal(text, code.ToString());
        Assert.Equal(new DeviceStandardCode(text), code);
        Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(code));
        Assert.Equal(code, JsonSerializer.Deserialize<DeviceStandardCode>($"\"{text}\""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Fid2")]
    [InlineData("goldcard dcu")]
    [InlineData("-fid2")]
    [InlineData("fid2-")]
    [InlineData("a--b")]
    [InlineData("fid2\n")]
    public void Badly_formed_code_is_refused(string text)
        => Assert.Contains($"'{text}'", Assert.Throws<ArgumentException>(() => new DeviceStandardCode(text)).Message, StringComparison.Ordinal);

    [Fact]
    public void Badly_formed_json_code_is_refused_as_json()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DeviceStandardCode>("\"Not a code\""));
}
