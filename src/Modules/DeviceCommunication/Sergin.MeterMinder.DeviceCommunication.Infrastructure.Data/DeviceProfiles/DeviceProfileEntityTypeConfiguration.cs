using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles;

/// <summary>
/// Applied by <see cref="DeviceCommunicationDbContext"/> itself rather than by the assembly scan, because the key columns need the
/// host's <see cref="DeviceKeyProtector"/>: the scan applies only configurations with a parameterless constructor.
/// </summary>
internal sealed class DeviceProfileEntityTypeConfiguration(DeviceKeyProtector keyProtector) : IEntityTypeConfiguration<DeviceProfile>
{
    /// <summary>The name every unique index on <c>dc.device_profile</c> starts with, which <c>TrySaveSyncAsync</c> matches.</summary>
    internal const string IndexPrefix = "ix_device_profile_";

    public void Configure(EntityTypeBuilder<DeviceProfile> builder)
    {
        builder.ToTable("device_profile");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasConversion<DeviceProfileIdConverter>()
            .ValueGeneratedNever();

        // DeviceManagement's device id: a reference into another module, so no foreign key. One live profile per device.
        builder.Property(p => p.DeviceId).HasConversion<DeviceReferenceConverter>().IsRequired();
        builder.HasIndex(p => p.DeviceId).IsUnique().HasDatabaseName(IndexPrefix + "device_id");

        // Backs IUniqueKeyRepository<LogicalDeviceName>; soft deletion makes it partial over live rows.
        builder.Property(p => p.LogicalDeviceName)
            .HasConversion<LogicalDeviceNameConverter>()
            .HasMaxLength(LogicalDeviceName.MaxLength);
        builder.HasIndex(p => p.LogicalDeviceName).IsUnique().HasDatabaseName(IndexPrefix + "logical_device_name");

        // The lookup key of a ciphered push, which carries the title in clear before its tag is checked.
        builder.Property(p => p.SystemTitle).HasConversion<SystemTitleConverter>().HasColumnType("bytea");
        builder.HasIndex(p => p.SystemTitle).IsUnique().HasDatabaseName(IndexPrefix + "system_title");

        // Null takes the model profile's connection profile, then the default record.
        builder.Property(p => p.ConnectionProfileId).HasConversion<ConnectionProfileIdConverter>();

        // Restrict, not the default cascade: a reference across an aggregate boundary must never delete the referrer. A soft
        // delete fires no foreign key, so DeleteConnectionProfileCommandValidator is what refuses a record in use.
        builder.HasOne<ConnectionProfile>()
            .WithMany()
            .HasForeignKey(p => p.ConnectionProfileId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Protected bytes, never the keys: see DeviceKeyProtector.
        // The non-generic overload: the converter is written for DeviceKey, the properties are DeviceKey? (EF passes no null).
        ValueConverter keyConverter = new DeviceKeyConverter(keyProtector);
        builder.Property(p => p.EncryptionKey).HasConversion(keyConverter).HasColumnType("bytea");
        builder.Property(p => p.AuthenticationKey).HasConversion(keyConverter).HasColumnType("bytea");
        builder.Property(p => p.MasterKey).HasConversion(keyConverter).HasColumnType("bytea");

        ValueConverter passwordConverter = new DevicePasswordConverter(keyProtector);
        builder.Property(p => p.Password).HasConversion(passwordConverter).HasColumnType("bytea");

        // A bigint, not Npgsql's default xid mapping for uint; NULL until a push is accepted.
        builder.Property(p => p.HighestPushCounter).HasConversion<long?>();

        builder.Property(p => p.LastReadAtUtc);

        // What the meter last answered for its firmware, normalized, and when. Never read by the connection rule.
        builder.Property(p => p.ReportedFirmware).HasMaxLength(DeviceProfile.ReportedFirmwareMaxLength);
        builder.Property(p => p.ReportedFirmwareAtUtc);

        // The device's model, read from its copy; a reference into DeviceManagement's id space, so no foreign key.
        builder.Property(p => p.DeviceModelId).HasConversion<DeviceModelReferenceConverter>();
        builder.HasIndex(p => p.DeviceModelId).HasDatabaseName(IndexPrefix + "device_model_id");

        // The firmware DM expects, read from its copy; a reference into DeviceManagement's id space, so no foreign key. The
        // source time is the concurrency token: two deliveries for one device must not leave the older one's value.
        builder.Property(p => p.ExpectedFirmwareId).HasConversion<FirmwareVersionReferenceConverter>();
        builder.HasIndex(p => p.ExpectedFirmwareId).HasDatabaseName(IndexPrefix + "expected_firmware_id");
        builder.Property(p => p.ExpectedFirmwareSourceAtUtc).IsConcurrencyToken();

        // The gateway DM has the meter under: as the expected firmware, a reference with no foreign key and its own source time as
        // a concurrency token, which also refuses an address saved for a gateway that changed meanwhile.
        builder.Property(p => p.GatewayDeviceId).HasConversion<DeviceReferenceConverter>();
        builder.Property(p => p.GatewaySourceAtUtc).IsConcurrencyToken();

        // Readiness asks for a gateway's meters, those with no address too, which the address index below leaves out.
        builder.HasIndex(p => p.GatewayDeviceId).HasDatabaseName(IndexPrefix + "gateway_device_id");

        // One live meter per address on a gateway's network. The filter names the live rows itself: the soft-delete convention
        // adds them only to an index that has no filter.
        builder.Property(p => p.GatewayNetworkId).HasConversion<GatewayNetworkIdConverter>();
        builder.Property(p => p.GatewayPhysicalAddress).HasConversion<GatewayPhysicalAddressConverter>().HasColumnType("bytea");
        builder.HasIndex(p => new { p.GatewayDeviceId, p.GatewayNetworkId, p.GatewayPhysicalAddress })
            .IsUnique()
            .HasDatabaseName(IDeviceCommunicationUnitOfWork.GatewayAddressIndex)
            .HasFilter("deleted_at_utc IS NULL AND gateway_physical_address IS NOT NULL");

        builder.Property(p => p.Status).HasConversion<string>().IsRequired();
        builder.Property(p => p.PendingReason).HasConversion<string>();
    }
}
