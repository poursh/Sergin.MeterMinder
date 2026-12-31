using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.FirmwareObjectLists;

/// <summary>
/// <c>dc.firmware_object_list</c> and its rows, <c>dc.firmware_cosem_object</c>. No foreign key to <c>dc.firmware_version</c>: that
/// is a copy of DeviceManagement's facts, which may arrive late, be removed or be filled again by Sync.
/// </summary>
internal sealed class FirmwareObjectListEntityTypeConfiguration : IEntityTypeConfiguration<FirmwareObjectList>
{
    public void Configure(EntityTypeBuilder<FirmwareObjectList> builder)
    {
        builder.ToTable("firmware_object_list");

        // The id is the firmware version's, never generated here.
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id)
            .HasColumnName("firmware_version_id")
            .HasConversion<FirmwareVersionReferenceConverter>()
            .ValueGeneratedNever();

        builder.Property(l => l.Revision).HasDefaultValue(0).IsRequired();
        builder.Property(l => l.Source).HasConversion<string>().IsRequired();
        builder.Property(l => l.PromotedFromProfileId).HasConversion<DeviceProfileIdConverter>();

        // Owned, as a model profile's firmware connections: a change to a row is a change to the list (one row version covers both).
        builder.OwnsMany(l => l.Objects, row =>
        {
            row.ToTable("firmware_cosem_object");
            row.WithOwner().HasForeignKey("firmware_version_id");
            row.Property(o => o.Obis).IsRequired();
            row.HasKey("firmware_version_id", nameof(FirmwareCosemObject.ClassId), nameof(FirmwareCosemObject.Obis));
            row.Property(o => o.ClassId).ValueGeneratedNever();
        });

        builder.Navigation(l => l.Objects)
            .HasField("objects")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
