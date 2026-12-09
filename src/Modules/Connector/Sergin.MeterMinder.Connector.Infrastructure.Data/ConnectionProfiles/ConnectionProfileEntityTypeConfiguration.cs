using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionProfiles.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionProfiles;

internal sealed class ConnectionProfileEntityTypeConfiguration : IEntityTypeConfiguration<ConnectionProfile>
{
    public void Configure(EntityTypeBuilder<ConnectionProfile> builder)
    {
        builder.ToTable("connection_profile");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Id)
            .HasConversion<ConnectionProfileIdConverter>()
            .ValueGeneratedNever();

        builder.Property(s => s.Name)
            .HasConversion<ConnectionProfileNameConverter>()
            .HasMaxLength(ConnectionProfileName.MaxLength)
            .IsRequired();

        builder.Property(s => s.ClientSap).HasConversion<ClientSapConverter>().IsRequired();

        builder.Property(s => s.ClientSystemTitle)
            .HasConversion<ClientSystemTitleConverter>()
            .HasMaxLength(ClientSystemTitle.Length)
            .IsRequired();

        builder.Property(s => s.SecurityPolicy).HasConversion<SecurityPolicyConverter>().IsRequired();

        builder.Property(s => s.ResponseTimeout).HasConversion<TimeoutSecondsConverter>().IsRequired();

        builder.Property(s => s.MaxPduSize).HasConversion<MaxPduSizeConverter>().IsRequired();

        builder.Property(s => s.IsDefault).IsRequired();

        // Backs IUniqueKeyRepository<ConnectionProfileName>; soft deletion makes it partial over live rows.
        builder.HasIndex(s => s.Name).IsUnique().HasDatabaseName("ix_connection_profile_name");

        // The models this record is the default for: values, owned, in their own table. A soft delete keeps owned rows, so
        // DeleteConnectionProfile clears them first; with that, the unique index holds a model to one live record.
        builder.OwnsMany(s => s.DeviceModelIds, model =>
        {
            model.ToTable("connection_profile_model");
            model.WithOwner().HasForeignKey("connection_profile_id");
            // The id is DeviceManagement's, never generated here: left to convention, a Guid key part is generated on add,
            // and EF would take a new mapping for an existing row and UPDATE it.
            model.Property(m => m.Value).HasColumnName("device_model_id").ValueGeneratedNever();
            model.HasKey("connection_profile_id", nameof(DeviceModelReference.Value));
            model.HasIndex(m => m.Value).IsUnique().HasDatabaseName("ix_connection_profile_model_device_model_id");
        });

        builder.Navigation(s => s.DeviceModelIds)
            .HasField("deviceModelIds")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // At most one live default is held by ex_connection_profile_one_default, a deferrable exclusion constraint the
        // InitialCreate migration adds by hand: a unique index is checked per row, so moving
        // the default from one record to another in one save would trip it whichever UPDATE ran first.
    }
}
