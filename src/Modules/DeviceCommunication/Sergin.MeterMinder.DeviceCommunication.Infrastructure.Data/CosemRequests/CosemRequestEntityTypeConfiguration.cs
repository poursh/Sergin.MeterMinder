using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemRequests;

/// <summary>
/// <c>dc.cosem_request</c>, a plain table like <c>dc.device</c>. No foreign key to the profile: profiles are soft deleted,
/// never removed, and the row is history. The enums are stored as lower-case text because the index filters name the status
/// values, and the Connector's raw SQL compares against them.
/// </summary>
internal sealed class CosemRequestEntityTypeConfiguration : IEntityTypeConfiguration<CosemRequest>
{
    private const string IndexPrefix = "ix_cosem_request_";

    public void Configure(EntityTypeBuilder<CosemRequest> builder)
    {
        builder.ToTable("cosem_request");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.DeviceProfileId).HasConversion<DeviceProfileIdConverter>().IsRequired();
        builder.Property(r => r.LogicalDeviceName).IsRequired();
        builder.Property(r => r.Obis).IsRequired();

        builder.Property(r => r.Operation).HasConversion(LowerCase<CosemOperation>()).IsRequired();
        builder.Property(r => r.Status).HasConversion(LowerCase<CosemRequestStatus>()).IsRequired();

        builder.Property(r => r.AccessSelector).HasColumnType("smallint");
        builder.Property(r => r.AccessXml).HasColumnType("text");

        builder.Property(r => r.ValueProtected).HasDefaultValue(false);

        builder.Property(r => r.RequestedAtUtc).IsRequired();

        builder.HasIndex(r => r.TaskRunItemId).IsUnique().HasDatabaseName(IndexPrefix + "task_run_item_id");

        builder.HasIndex(r => new { r.DeviceProfileId, r.RequestedAtUtc })
            .IsDescending(false, true)
            .HasDatabaseName(IndexPrefix + "device_profile_id_requested_at_utc");

        // One unfinished request per meter, across all three commands.
        builder.HasIndex(r => r.DeviceProfileId)
            .IsUnique()
            .HasFilter("status IN ('pending','claimed')")
            .HasDatabaseName(IndexPrefix + "one_unfinished");

        // What the Connector's claim query scans.
        builder.HasIndex(r => r.RequestedAtUtc)
            .HasFilter("status = 'pending'")
            .HasDatabaseName(IndexPrefix + "pending");
    }

    private static ValueConverter<TEnum, string> LowerCase<TEnum>()
        where TEnum : struct, Enum =>
        new(
            value => value.ToString().ToLowerInvariant(),
            text => Enum.Parse<TEnum>(text, true));
}
