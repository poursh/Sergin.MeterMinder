using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Devices;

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

        builder.Property(m => m.SourceOccurredAtUtc).IsRequired();
    }
}
