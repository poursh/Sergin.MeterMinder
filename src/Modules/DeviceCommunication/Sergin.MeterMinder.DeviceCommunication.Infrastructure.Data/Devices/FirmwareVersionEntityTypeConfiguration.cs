using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices;

internal sealed class FirmwareVersionEntityTypeConfiguration : IEntityTypeConfiguration<FirmwareVersion>
{
    public void Configure(EntityTypeBuilder<FirmwareVersion> builder)
    {
        builder.ToTable("firmware_version");

        // The id is DeviceManagement's, never generated here.
        builder.HasKey(f => f.FirmwareVersionId).HasName("pk_firmware_version");

        builder.Property(f => f.FirmwareVersionId)
            .HasConversion<FirmwareVersionReferenceConverter>()
            .ValueGeneratedNever();

        builder.Property(f => f.DeviceModelId)
            .HasConversion<DeviceModelReferenceConverter>()
            .IsRequired();

        // The firmware of a model is looked up by the model (the model panel, the removal rule).
        builder.HasIndex(f => f.DeviceModelId).HasDatabaseName("ix_firmware_version_device_model_id");

        builder.Property(f => f.Version).IsRequired();

        // The concurrency token, as on the copy of the models: a stale save is refused rather than moving the time back.
        builder.Property(f => f.SourceOccurredAtUtc).IsRequired().IsConcurrencyToken();
    }
}
