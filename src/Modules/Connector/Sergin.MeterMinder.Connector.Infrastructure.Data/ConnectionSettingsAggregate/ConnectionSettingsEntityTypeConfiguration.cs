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

        // At most one live default is held by ex_connection_settings_one_default, a deferrable exclusion constraint the
        // InitialCreate migration adds by hand: a unique index is checked per row, so moving
        // the default from one record to another in one save would trip it whichever UPDATE ran first.
    }
}
