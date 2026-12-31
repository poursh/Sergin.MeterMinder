using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices;

internal sealed class DeviceModelEntityTypeConfiguration : IEntityTypeConfiguration<DeviceModel>
{
    public void Configure(EntityTypeBuilder<DeviceModel> builder)
    {
        builder.ToTable("device_model");

        // The id is DeviceManagement's, never generated here.
        builder.HasKey(m => m.DeviceModelId).HasName("pk_device_model");

        builder.Property(m => m.DeviceModelId)
            .HasConversion<DeviceModelReferenceConverter>()
            .ValueGeneratedNever();

        builder.Property(m => m.Name).IsRequired();

        builder.Property(m => m.ManufacturerId)
            .HasConversion<ManufacturerReferenceConverter>()
            .IsRequired();

        // The default is for a row written without the column (dev-seed.sql) and for those copied before it existed, which Sync
        // corrects.
        builder.Property(m => m.Kind)
            .HasConversion<DeviceKindConverter>()
            .HasDefaultValue(DeviceKind.Meter)
            .IsRequired();

        // The concurrency token: a sync loads a row long before it saves, and a consumer may write the row in between;
        // the stale save is then refused rather than overwriting a newer event or moving the time back.
        builder.Property(m => m.SourceOccurredAtUtc).IsRequired().IsConcurrencyToken();
    }
}
