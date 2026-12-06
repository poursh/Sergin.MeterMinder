using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.MeterMinder.Hosts.Connector.Identification;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

/// <summary>
/// <see cref="SystemTitle.From"/> (FID2 §4.1) is the inverse of the listener's <see cref="PushAuthenticator.TitleMatchesName"/>
/// and builds the title a simulated meter sends; <see cref="LogicalDeviceName.IsValid"/> accepts only FID2 §4.2 names.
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
        var title = SystemTitle.From(new LogicalDeviceName(name));

        Assert.Equal(SystemTitle.Length, title.Value.Length);
        Assert.True(PushAuthenticator.TitleMatchesName(title.Value, name));
    }

    [Fact]
    public void From_IsTheTitleASimulatedMeterSends()
    {
        var identity = new MeterIdentity("SRG", 90, MeterType.SinglePhase, 7, 2026, 10000001);

        Assert.Equal(identity.SystemTitle, SystemTitle.From(new LogicalDeviceName(identity.LogicalDeviceName)).Value);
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
        => Assert.Equal(valid, LogicalDeviceName.IsValid(name));

    [Fact]
    public void Titles_AreEqualByValue()
        => Assert.Equal(SystemTitle.From(new LogicalDeviceName("SRG0010710000001")), new SystemTitle(PushTitle()));

    private static byte[] PushTitle() => SystemTitle.From(new LogicalDeviceName("SRG0010710000001")).Value.ToArray();
}
