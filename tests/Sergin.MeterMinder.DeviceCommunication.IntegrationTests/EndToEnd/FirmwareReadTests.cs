using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>
/// The firmware a meter reports: read in its own request after the first-contact reads (loopback, with the simulator), and
/// the profile's rule for what to store and when to publish.
/// </summary>
public class FirmwareReadTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task First_contact_reads_firmware_and_records_it()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1);

        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 1, wait);

        (Guid profileId, string raw, DateTimeOffset readAt) = Assert.Single(system.Profiles.Firmwares);
        Assert.Equal("1.0.0", raw);
        Assert.Equal(Assert.Single(system.Profiles.Reads).ProfileId, profileId);
        Assert.InRange(readAt, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Empty(system.OnlineDevices.Failures);
    }

    // Review Focus 2: a meter without the object refuses the firmware read; the clock, serial and energy are still recorded.
    [Fact]
    public async Task Refused_firmware_read_still_records_clock_serial_energy()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1, simulator: new() { ["FirmwareVersion"] = string.Empty });

        await system.WaitForAsync(online => online.LastReadings.Count == 1 && online.Failures.Count == 1, wait);

        DeviceReading reading = Assert.Single(system.OnlineDevices.LastReadings);
        Assert.Equal(reading.LogicalDeviceName[^8..], reading.SerialNumber);
        Assert.Single(system.Profiles.Reads);
        Assert.Empty(system.Profiles.Firmwares);
        DeviceFailure failure = Assert.Single(system.OnlineDevices.Failures);
        Assert.Equal("read-firmware", failure.Step);
        Assert.Equal(1, system.OnlineDevices.OnlineCount);
    }

    [Fact]
    public async Task Mismatch_share_makes_that_share_of_meters_report_the_other_version()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(
            4, simulator: new() { ["FirmwareVersion"] = "1.0.0", ["MismatchShare"] = "0.5", ["MismatchVersion"] = "0.9.0" });

        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 4, wait);

        Assert.Equal(2, system.Profiles.Firmwares.Count(f => f.Raw == "0.9.0"));
        Assert.Equal(2, system.Profiles.Firmwares.Count(f => f.Raw == "1.0.0"));
    }

    [Fact]
    public void Each_standard_names_the_firmware_object()
    {
        var standards = new DeviceStandardRegistry([new Fid2Standard()]);

        Assert.Equal("1-0:0.2.0.255", standards.Get(Fid2Standard.StandardCode).FirmwareObis);
        Assert.Equal("1-0:0.2.0.255", standards.Get(DeviceStandardCode.Generic).FirmwareObis);
    }

    // Review Focus 3.
    [Fact]
    public void Same_text_twice_publishes_one_event()
    {
        DeviceProfile profile = NewProfile();
        DateTime first = new(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);

        Assert.True(profile.ReportFirmware("1.0.0", first));
        Assert.False(profile.ReportFirmware("1.0.0", first.AddHours(1)));

        DeviceFirmwareReportedDomainEvent raised = Assert.Single(profile.DomainEvents.OfType<DeviceFirmwareReportedDomainEvent>());
        Assert.Equal("1.0.0", raised.Firmware);
        Assert.Equal(first, raised.ReadAtUtc);
        Assert.Equal(profile.DeviceId, raised.DeviceId);
        Assert.Equal(profile.Id, raised.ProfileId);
    }

    [Fact]
    public void Changed_text_publishes_again()
    {
        DeviceProfile profile = NewProfile();
        DateTime first = new(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);

        profile.ReportFirmware("1.0.0", first);
        profile.ReportFirmware("1.1.0", first.AddHours(1));
        profile.ReportFirmware("1.0.0", first.AddHours(2));

        Assert.Equal(
            ["1.0.0", "1.1.0", "1.0.0"],
            profile.DomainEvents.OfType<DeviceFirmwareReportedDomainEvent>().Select(e => e.Firmware));
        Assert.Equal("1.0.0", profile.ReportedFirmware);
    }

    [Fact]
    public void Trailing_nul_and_spaces_are_trimmed()
    {
        DeviceProfile profile = NewProfile();
        DateTime at = new(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);

        profile.ReportFirmware("  1.0.0 \0\0\0", at);

        Assert.Equal("1.0.0", profile.ReportedFirmware);
        Assert.Equal("1.0.0", Assert.Single(profile.DomainEvents.OfType<DeviceFirmwareReportedDomainEvent>()).Firmware);

        // The padded and the clean text are one text: the second report is no change.
        Assert.False(profile.ReportFirmware("1.0.0", at.AddMinutes(5)));
    }

    [Theory]
    [InlineData("1.2.3\r\n")]
    [InlineData("\t1.2.3\t")]
    [InlineData("1.2.3\0\r\n \0")]
    public void Trailing_white_space_of_any_kind_is_trimmed(string raw)
    {
        DeviceProfile profile = NewProfile();

        profile.ReportFirmware(raw, new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc));

        Assert.Equal("1.2.3", profile.ReportedFirmware);
    }

    [Fact]
    public void Read_now_updates_read_time_even_when_unchanged()
    {
        DeviceProfile profile = NewProfile();
        DateTime first = new(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);
        DateTime second = first.AddHours(3);

        profile.ReportFirmware("1.0.0", first);
        bool published = profile.ReportFirmware("1.0.0\0", second);

        Assert.False(published);
        Assert.Equal(second, profile.ReportedFirmwareAtUtc);
        Assert.Single(profile.DomainEvents.OfType<DeviceFirmwareReportedDomainEvent>());
    }

    // A meter that answers nothing readable says nothing: the stored text and its time stay.
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\0\0\0")]
    public void A_text_with_nothing_in_it_changes_nothing(string raw)
    {
        DeviceProfile profile = NewProfile();
        DateTime first = new(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);
        profile.ReportFirmware("1.0.0", first);

        bool published = profile.ReportFirmware(raw, first.AddHours(1));

        Assert.False(published);
        Assert.Equal("1.0.0", profile.ReportedFirmware);
        Assert.Equal(first, profile.ReportedFirmwareAtUtc);
        Assert.Single(profile.DomainEvents.OfType<DeviceFirmwareReportedDomainEvent>());
    }

    private static DeviceProfile NewProfile()
        => DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), deviceModelId: null, name: null);
}
