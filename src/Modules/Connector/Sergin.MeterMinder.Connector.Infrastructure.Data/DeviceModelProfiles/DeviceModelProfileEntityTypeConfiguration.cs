using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionProfiles.Converters;
using Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceModelProfiles.Converters;
using Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceProfiles.Converters;
using Sergin.MeterMinder.Connector.Infrastructure.Data.Devices.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceModelProfiles;

/// <summary>
/// Applied by <see cref="ConnectorDbContext"/> itself, like <see cref="DeviceProfileEntityTypeConfiguration"/>, because the key
/// columns need the host's <see cref="DeviceKeyProtector"/>.
/// </summary>
internal sealed class DeviceModelProfileEntityTypeConfiguration(DeviceKeyProtector keyProtector) : IEntityTypeConfiguration<DeviceModelProfile>
{
    /// <summary>The name every unique index on <c>cn.device_model_profile</c> starts with, which <c>TrySaveSyncAsync</c> matches.</summary>
    internal const string IndexPrefix = "ix_device_model_profile_";

    public void Configure(EntityTypeBuilder<DeviceModelProfile> builder)
    {
        builder.ToTable("device_model_profile");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Id)
            .HasConversion<DeviceModelProfileIdConverter>()
            .ValueGeneratedNever();

        // DeviceManagement's device model id: a reference into another module, so no foreign key. One live profile per model;
        // soft deletion makes the index partial over live rows.
        builder.Property(p => p.DeviceModelId).HasConversion<DeviceModelReferenceConverter>().IsRequired();
        builder.HasIndex(p => p.DeviceModelId).IsUnique().HasDatabaseName(IndexPrefix + "device_model_id");

        builder.Property(p => p.Standard).HasConversion<DeviceStandardCodeConverter>().IsRequired();

        builder.Property(p => p.ConnectionProfileId).HasConversion<ConnectionProfileIdConverter>();

        // Restrict, as on the device profile: a soft delete fires no foreign key, so the delete validator refuses a record in use.
        builder.HasOne<ConnectionProfile>()
            .WithMany()
            .HasForeignKey(p => p.ConnectionProfileId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Protected bytes, never the keys: see DeviceKeyProtector.
        ValueConverter keyConverter = new DeviceKeyConverter(keyProtector);
        builder.Property(p => p.EncryptionKey).HasConversion(keyConverter).HasColumnType("bytea");
        builder.Property(p => p.AuthenticationKey).HasConversion(keyConverter).HasColumnType("bytea");
        builder.Property(p => p.MasterKey).HasConversion(keyConverter).HasColumnType("bytea");
    }
}
