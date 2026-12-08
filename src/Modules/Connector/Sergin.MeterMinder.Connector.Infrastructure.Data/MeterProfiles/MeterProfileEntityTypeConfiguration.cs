using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionSettingsAggregate.Converters;
using Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles;

/// <summary>
/// Applied by <see cref="ConnectorDbContext"/> itself rather than by the assembly scan, because the key columns need the
/// host's <see cref="MeterKeyProtector"/>: the scan applies only configurations with a parameterless constructor.
/// </summary>
internal sealed class MeterProfileEntityTypeConfiguration(MeterKeyProtector keyProtector) : IEntityTypeConfiguration<MeterProfile>
{
    /// <summary>The name every unique index on <c>cn.meter_profile</c> starts with, which <c>TrySaveMeterProfilesAsync</c> matches.</summary>
    internal const string IndexPrefix = "ix_meter_profile_";

    public void Configure(EntityTypeBuilder<MeterProfile> builder)
    {
        builder.ToTable("meter_profile");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasConversion<MeterProfileIdConverter>()
            .ValueGeneratedNever();

        // DeviceManagement's device id: a reference into another module, so no foreign key. One live profile per device.
        builder.Property(p => p.DeviceId).HasConversion<DeviceReferenceConverter>().IsRequired();
        builder.HasIndex(p => p.DeviceId).IsUnique().HasDatabaseName(IndexPrefix + "device_id");

        // Backs IUniqueKeyRepository<LogicalDeviceName>; soft deletion makes it partial over live rows.
        builder.Property(p => p.LogicalDeviceName)
            .HasConversion<LogicalDeviceNameConverter>()
            .HasMaxLength(LogicalDeviceName.Length);
        builder.HasIndex(p => p.LogicalDeviceName).IsUnique().HasDatabaseName(IndexPrefix + "logical_device_name");

        // The lookup key of a ciphered push, which carries the title in clear before its tag is checked.
        builder.Property(p => p.SystemTitle).HasConversion<SystemTitleConverter>().HasColumnType("bytea");
        builder.HasIndex(p => p.SystemTitle).IsUnique().HasDatabaseName(IndexPrefix + "system_title");

        builder.Property(p => p.ConnectionSettingsId).HasConversion<ConnectionSettingsIdConverter>().IsRequired();

        // Restrict, not the default cascade: a reference across an aggregate boundary must never delete the referrer. A soft
        // delete fires no foreign key, so DeleteConnectionSettingsCommandValidator is what refuses a record in use.
        builder.HasOne<ConnectionSettings>()
            .WithMany()
            .HasForeignKey(p => p.ConnectionSettingsId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        // Protected bytes, never the keys: see MeterKeyProtector.
        // The non-generic overload: the converter is written for MeterKey, the properties are MeterKey? (EF passes no null).
        ValueConverter keyConverter = new MeterKeyConverter(keyProtector);
        builder.Property(p => p.EncryptionKey).HasConversion(keyConverter).HasColumnType("bytea");
        builder.Property(p => p.AuthenticationKey).HasConversion(keyConverter).HasColumnType("bytea");
        builder.Property(p => p.MasterKey).HasConversion(keyConverter).HasColumnType("bytea");

        // A bigint, not Npgsql's default xid mapping for uint; NULL until a push is accepted.
        builder.Property(p => p.HighestPushCounter).HasConversion<long?>();

        builder.Property(p => p.LastReadAtUtc);

        builder.Ignore(p => p.Status);
    }
}
