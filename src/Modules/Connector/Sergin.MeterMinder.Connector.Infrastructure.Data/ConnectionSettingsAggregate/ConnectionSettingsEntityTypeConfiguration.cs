using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionSettingsAggregate.Converters;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionSettingsAggregate;

internal sealed class ConnectionSettingsEntityTypeConfiguration : IEntityTypeConfiguration<ConnectionSettings>
{
    public void Configure(EntityTypeBuilder<ConnectionSettings> builder)
    {
        builder.ToTable("connection_settings");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Id)
            .HasConversion<ConnectionSettingsIdConverter>()
            .ValueGeneratedNever();

        builder.Property(s => s.Name)
            .HasConversion<ConnectionSettingsNameConverter>()
            .HasMaxLength(ConnectionSettingsName.MaxLength)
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

        // Backs IUniqueKeyRepository<ConnectionSettingsName>; soft deletion makes it partial over live rows.
        builder.HasIndex(s => s.Name).IsUnique().HasDatabaseName("ix_connection_settings_name");

        // The models this record is the default for: values, owned, in their own table. A soft delete keeps owned rows, so
        // DeleteConnectionSettings clears them first; with that, the unique index holds a model to one live record.
        builder.OwnsMany(s => s.DeviceModelIds, model =>
        {
            model.ToTable("connection_settings_model");
            model.WithOwner().HasForeignKey("connection_settings_id");
            // The id is DeviceManagement's, never generated here: left to convention, a Guid key part is generated on add,
            // and EF would take a new mapping for an existing row and UPDATE it.
            model.Property(m => m.Value).HasColumnName("device_model_id").ValueGeneratedNever();
            model.HasKey("connection_settings_id", nameof(DeviceModelReference.Value));
            model.HasIndex(m => m.Value).IsUnique().HasDatabaseName("ix_connection_settings_model_device_model_id");
        });

        builder.Navigation(s => s.DeviceModelIds)
            .HasField("deviceModelIds")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // At most one live default is held by ex_connection_settings_one_default, a deferrable exclusion constraint the
        // InitialCreate migration adds by hand: a unique index is checked per row, so moving
        // the default from one record to another in one save would trip it whichever UPDATE ran first.
    }
}
