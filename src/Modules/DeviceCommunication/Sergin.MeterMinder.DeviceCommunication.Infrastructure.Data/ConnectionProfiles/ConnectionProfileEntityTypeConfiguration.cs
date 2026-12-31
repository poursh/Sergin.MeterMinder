using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles;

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

        // The database default is for the records from before the limit existed.
        builder.Property(s => s.MaxParallelAssociations)
            .HasConversion<MaxParallelAssociationsConverter>()
            .HasDefaultValue(new MaxParallelAssociations(MaxParallelAssociations.Min))
            .IsRequired();

        builder.Property(s => s.ClockTimeZone).HasConversion<ClockTimeZoneConverter>().HasMaxLength(ClockTimeZone.MaxLength);

        // Backs IUniqueKeyRepository<ConnectionProfileName>; soft deletion makes it partial over live rows.
        builder.HasIndex(s => s.Name).IsUnique().HasDatabaseName("ix_connection_profile_name");

        // At most one live default is held by ex_connection_profile_one_default, a deferrable exclusion constraint the
        // InitialCreate migration adds by hand: a unique index is checked per row, so moving
        // the default from one record to another in one save would trip it whichever UPDATE ran first.
    }
}
