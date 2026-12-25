using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.Converters;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels.Converters;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels;

/// <summary>
/// The entity's own shape. Its relationship to the owner is configured from the owner's side, in
/// <see cref="ManufacturerEntityTypeConfiguration"/>, which also explains why this is a regular entity type and
/// not an owned one.
/// </summary>
internal sealed class DeviceModelEntityTypeConfiguration : IEntityTypeConfiguration<DeviceModel>
{
    public void Configure(EntityTypeBuilder<DeviceModel> builder)
    {
        builder.HasKey(model => model.Id);

        builder.Property(model => model.Id)
            .HasConversion<DeviceModelInternalIdConverter>()
            .ValueGeneratedNever();

        builder.Property(model => model.ManufacturerId)
            .HasConversion<ManufacturerIdConverter>();

        builder.Property(model => model.Name)
            .HasConversion<DeviceModelNameConverter>()
            .IsRequired();

        // The default is for a row written without the column; the models that existed before it are meters.
        builder.Property(model => model.Kind)
            .HasConversion<DeviceKindConverter>()
            .HasDefaultValue(DeviceKind.Meter)
            .IsRequired();

        // The versions are the model's own, as the models are the manufacturer's. ClientCascade: the database constraint is (the migration says it)
        // ON DELETE RESTRICT (a real delete of a model with versions must fail), while EF still treats a version dropped from
        // the collection as deleted with its foreign key kept, which the soft-delete and row-version interceptors rely on —
        // Restrict would null the key of a dropped version and hide its manufacturer from them.
        builder.HasMany(model => model.Firmware)
            .WithOne()
            .HasForeignKey(version => version.DeviceModelId)
            .IsRequired()
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.Navigation(model => model.Firmware)
            .HasField("firmware")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        // Manufacturer.AddModel refuses a duplicate name; this is the guarantee under a race.
        builder.HasIndex(model => new { model.ManufacturerId, model.Name }).IsUnique();
    }
}
