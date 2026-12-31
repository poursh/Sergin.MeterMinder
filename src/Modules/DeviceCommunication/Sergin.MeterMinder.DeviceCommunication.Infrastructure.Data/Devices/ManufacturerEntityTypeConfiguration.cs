using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices;

internal sealed class ManufacturerEntityTypeConfiguration : IEntityTypeConfiguration<Manufacturer>
{
    public void Configure(EntityTypeBuilder<Manufacturer> builder)
    {
        builder.ToTable("manufacturer");

        // The id is DeviceManagement's, never generated here.
        builder.HasKey(m => m.ManufacturerId).HasName("pk_manufacturer");

        builder.Property(m => m.ManufacturerId)
            .HasConversion<ManufacturerReferenceConverter>()
            .ValueGeneratedNever();

        builder.Property(m => m.Name).IsRequired();

        // The concurrency token: a sync loads a row long before it saves, and a consumer may write the row in between;
        // the stale save is then refused rather than overwriting a newer event or moving the time back.
        builder.Property(m => m.SourceOccurredAtUtc).IsRequired().IsConcurrencyToken();
    }
}
