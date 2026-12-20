using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Devices;

/// <summary>
/// A plain table, not an aggregate: no audit, soft delete, scope or row version, so a report never touches the device row.
/// No foreign key to the device either: a report may arrive for a device the consumer then finds deleted, and a device
/// is only ever soft deleted.
/// </summary>
internal sealed class DeviceFirmwareReportEntityTypeConfiguration : IEntityTypeConfiguration<DeviceFirmwareReport>
{
    public void Configure(EntityTypeBuilder<DeviceFirmwareReport> builder)
    {
        builder.ToTable("device_firmware_report");

        builder.HasKey(r => r.DeviceId).HasName("pk_device_firmware_report");

        builder.Property(r => r.DeviceId)
            .HasConversion<DeviceInternalIdConverter>()
            .ValueGeneratedNever();

        builder.Property(r => r.Firmware).HasMaxLength(DeviceFirmwareReport.MaxFirmwareLength).IsRequired();

        builder.Property(r => r.ReadAtUtc).IsRequired();

        // The concurrency token: two reports for one device may be handled at once; the later save is refused and retried.
        builder.Property(r => r.SourceOccurredAtUtc).IsRequired().IsConcurrencyToken();
    }
}
