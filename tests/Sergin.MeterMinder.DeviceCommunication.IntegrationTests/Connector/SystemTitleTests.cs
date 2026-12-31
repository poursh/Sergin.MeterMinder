using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>
/// <see cref="Fid2Standard.Derive"/> (FID2 §4.1) packs the four parts of the name into the title
/// and builds the title a simulated meter sends; <see cref="Fid2Standard.IsFid2Name"/> accepts only FID2 §4.2 names.
/// </summary>
public class SystemTitleTests
{
    [Theory]
    [InlineData("SRG0010710000001", "5352470170989681")]
    [InlineData("ABC2551599999999", "414243FFF5F5E0FF")]
    [InlineData("XYZ0000000000000", "58595A0000000000")]
    [InlineData("SRG0010726843545", "5352470171999999")]
    public void From_PacksTheManufacturerTypesAndSerial(string name, string titleHex)
    {
        Assert.Equal(titleHex, Convert.ToHexString(Fid2Standard.Derive(new LogicalDeviceName(name)).Value));
    }

    [Fact]
    public void From_IsTheTitleASimulatedMeterSends()
    {
        var identity = new MeterIdentity("SRG", 90, MeterType.SinglePhase, 7, 2026, 10000001);

        Assert.Equal(identity.SystemTitle, Fid2Standard.Derive(new LogicalDeviceName(identity.LogicalDeviceName)).Value);
    }

    [Theory]
    [InlineData("SRG0010710000001", true)]
    [InlineData("SRG001071000000", false)]
    [InlineData("SRG00107100000011", false)]
    [InlineData("srg0010710000001", false)]
    [InlineData("SR10010710000001", false)]
    [InlineData("SRG2560710000001", false)]
    [InlineData("SRG0011610000001", false)]
    [InlineData("SRG001071000000A", false)]
    [InlineData("device-123456789", false)]
    public void IsValid_AcceptsOnlyFid2Names(string name, bool valid)
        => Assert.Equal(valid, Fid2Standard.IsFid2Name(name));

    [Fact]
    public void Titles_AreEqualByValue()
        => Assert.Equal(Fid2Standard.Derive(new LogicalDeviceName("SRG0010710000001")), new SystemTitle(PushTitle()));

    private static byte[] PushTitle() => Fid2Standard.Derive(new LogicalDeviceName("SRG0010710000001")).Value.ToArray();
}
