using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceProfiles.Converters;
using Sergin.MeterMinder.Connector.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Devices;

internal sealed class DeviceEntityTypeConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("device");

        // The id is DeviceManagement's, never generated here.
        builder.HasKey(d => d.DeviceId).HasName("pk_device");

        builder.Property(d => d.DeviceId)
            .HasConversion<DeviceReferenceConverter>()
            .ValueGeneratedNever();

        builder.Property(d => d.DeviceIdText).IsRequired();

        builder.Property(d => d.DeviceModelId)
            .HasConversion<DeviceModelReferenceConverter>()
            .IsRequired();

        // The concurrency token: a sync loads a row long before it saves, and a consumer may write the row in between;
        // the stale save is then refused rather than overwriting a newer event or moving the time back.
        builder.Property(d => d.SourceOccurredAtUtc).IsRequired().IsConcurrencyToken();
    }
}
