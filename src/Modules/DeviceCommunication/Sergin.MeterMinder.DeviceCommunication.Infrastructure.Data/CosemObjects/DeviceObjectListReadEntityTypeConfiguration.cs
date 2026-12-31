using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemObjects;

/// <summary><c>dc.device_object_list_read</c>, one row per device profile. No foreign key, as on <c>dc.cosem_object</c>.</summary>
internal sealed class DeviceObjectListReadEntityTypeConfiguration : IEntityTypeConfiguration<DeviceObjectListReadRecord>
{
    public void Configure(EntityTypeBuilder<DeviceObjectListReadRecord> builder)
    {
        builder.ToTable("device_object_list_read");

        builder.HasKey(r => r.DeviceProfileId);
        builder.Property(r => r.DeviceProfileId).ValueGeneratedNever();
    }
}
