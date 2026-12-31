using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices;

/// <summary><c>dc.device_presence</c>, one row per device profile. No foreign key: a row must never hold up a profile's delete.</summary>
internal sealed class DevicePresenceEntityTypeConfiguration : IEntityTypeConfiguration<DevicePresence>
{
    public void Configure(EntityTypeBuilder<DevicePresence> builder)
    {
        builder.ToTable("device_presence");

        builder.HasKey(p => p.DeviceProfileId);
        builder.Property(p => p.DeviceProfileId).ValueGeneratedNever();
        builder.Property(p => p.Connector).IsRequired();

        // Each renewal deletes the Connector's other rows.
        builder.HasIndex(p => p.Connector).HasDatabaseName("ix_device_presence_connector");
    }
}
