using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

/// <summary>
/// <see cref="Fid2Standard.Derive"/> (FID2 §4.1) is the inverse of the listener's <see cref="PushAuthenticator.TitleMatchesName"/>
/// and builds the title a simulated meter sends; <see cref="Fid2Standard.IsFid2Name"/> accepts only FID2 §4.2 names.
/// </summary>
public class SystemTitleTests
{
    [Theory]
    [InlineData("SRG0010710000001")]
    [InlineData("ABC2551599999999")]
    [InlineData("XYZ0000000000000")]
    [InlineData("SRG0010726843545")]
    public void From_IsTheInverseOfTitleMatchesName(string name)
    {
        SystemTitle title = Fid2Standard.Derive(new LogicalDeviceName(name));

        Assert.Equal(SystemTitle.Length, title.Value.Length);
        Assert.True(PushAuthenticator.TitleMatchesName(title.Value, name));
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
