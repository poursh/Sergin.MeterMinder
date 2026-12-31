using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles;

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
