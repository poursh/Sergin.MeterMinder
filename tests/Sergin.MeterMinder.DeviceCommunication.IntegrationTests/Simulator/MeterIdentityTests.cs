using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

// Expected values are the worked examples in FID2 Package 1 §4.1.2 (system title) and §4.2.1 (logical device name).
public class MeterIdentityTests
{
    private static readonly MeterIdentity farab = new("FAR", 12, MeterType.SinglePhase, 7, 2026, 12345678);

    [Fact]
    public void LogicalDeviceName_MatchesTheFid2Example()
        => Assert.Equal("FAR0010712345678", farab.LogicalDeviceName);

    [Fact]
    public void SystemTitle_MatchesTheFid2Example()
        => Assert.Equal(new byte[] { 0x46, 0x41, 0x52, 0x01, 0x70, 0xBC, 0x61, 0x4E }, farab.SystemTitle);

    [Fact]
    public void SerialNumber_IsEightDigits()
        => Assert.Equal("12345678", farab.SerialNumber);

    [Fact]
    public void UtilityDeviceId_IsManufacturerTypeYearSerial()
        => Assert.Equal("12012612345678", farab.UtilityDeviceId);

    [Fact]
    public void Serial_AboveEightDigits_IsRefused()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new MeterIdentity("FAR", 12, MeterType.SinglePhase, 7, 2026, 99_999_999u + 1));

    [Fact]
    public void Manufacturer_MustBeThreeLetters()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new MeterIdentity("FA1", 12, MeterType.SinglePhase, 7, 2026, 1));
}
