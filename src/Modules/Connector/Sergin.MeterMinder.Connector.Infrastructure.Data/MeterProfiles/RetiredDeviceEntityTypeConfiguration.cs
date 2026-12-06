using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles;

internal sealed class RetiredDeviceEntityTypeConfiguration : IEntityTypeConfiguration<RetiredDevice>
{
    public void Configure(EntityTypeBuilder<RetiredDevice> builder)
    {
        builder.ToTable("retired_device");

        builder.HasKey(d => d.DeviceId);

        builder.Property(d => d.DeviceId)
            .HasConversion<DeviceReferenceConverter>()
            .ValueGeneratedNever();
    }
}
