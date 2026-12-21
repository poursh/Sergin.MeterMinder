using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels.Converters;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels;

/// <summary>
/// The entity's own shape. Its relationship to the owning device model is configured from the model's side, in
/// <see cref="DeviceModelEntityTypeConfiguration"/>.
/// </summary>
internal sealed class FirmwareVersionEntityTypeConfiguration : IEntityTypeConfiguration<FirmwareVersion>
{
    public void Configure(EntityTypeBuilder<FirmwareVersion> builder)
    {
        builder.HasKey(version => version.Id);

        builder.Property(version => version.Id)
            .HasConversion<FirmwareVersionIdConverter>()
            .ValueGeneratedNever();

        builder.Property(version => version.DeviceModelId)
            .HasConversion<DeviceModelInternalIdConverter>();

        builder.Property(version => version.Version)
            .HasConversion<FirmwareVersionTextConverter>()
            .IsRequired();

        builder.Property(version => version.ReleaseDate)
            .IsRequired(false);

        builder.Property(version => version.Note)
            .HasConversion<FirmwareVersionNoteConverter>()
            .IsRequired(false);

        // Manufacturer.AddFirmware refuses a duplicate text; this is the guarantee under a race. Partial over live
        // rows by the soft-delete feature, so a removed version's text is free again.
        builder.HasIndex(version => new { version.DeviceModelId, version.Version }).IsUnique();
    }
}
