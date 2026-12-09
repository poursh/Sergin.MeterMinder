using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Devices;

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

        builder.Property(m => m.SourceOccurredAtUtc).IsRequired();
    }
}
