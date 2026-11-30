using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;

public class Manufacturer : AggregateRoot<ManufacturerId>
{
    private readonly List<DeviceModel> models = [];

    private Manufacturer() { }

    public ManufacturerName Name { get; private set; }
    public ManufacturerAddress? Address { get; private set; }

    public IReadOnlyCollection<DeviceModel> Models => models;

    public static Manufacturer Create(ManufacturerName name, ManufacturerAddress? address = null)
    {
        return new Manufacturer
        {
            Id = new ManufacturerId(Guid.CreateVersion7()),
            Name = name,
            Address = address
        };
    }

    public void Update(ManufacturerName name, ManufacturerAddress? address)
    {
        Name = name;
        Address = address;
    }

    /// <summary>
    /// The only way a model comes into being. Refuses a name this manufacturer already uses — the invariant
    /// the aggregate exists to hold; <c>ix_device_model_manufacturer_id_name</c> is the guarantee under a race.
    /// Requires the manufacturer to have been loaded with its models
    /// (<c>IManufacturerRepository.GetWithModelsAsync</c>); on a manufacturer loaded through <c>GetAsync</c>
    /// the collection is empty and the check cannot see existing names.
    /// </summary>
    public ErrorOr<DeviceModel> AddModel(DeviceModelName name)
    {
        if (models.Exists(model => model.Name == name))
        {
            return NameInUse();
        }

        var model = DeviceModel.Create(Id, name);
        models.Add(model);

        return model;
    }

    /// <summary>
    /// Renames one of this manufacturer's models. Refuses a name another model of this manufacturer already uses,
    /// with the same error <see cref="AddModel"/> returns; renaming a model to its own current name succeeds.
    /// Requires the manufacturer to have been loaded with its models (<c>GetWithModelsAsync</c>).
    /// </summary>
    public ErrorOr<DeviceModel> RenameModel(DeviceModelInternalId id, DeviceModelName name)
    {
        DeviceModel? model = models.Find(candidate => candidate.Id == id);

        if (model is null)
        {
            return Error.NotFound();
        }

        if (models.Exists(other => other.Id != id && other.Name == name))
        {
            return NameInUse();
        }

        model.Rename(name);

        return model;
    }

    /// <summary>
    /// Removes one of this manufacturer's models. The model is dropped from the collection; Manufacturer is
    /// soft-deletable and the model inherits it, so <c>SoftDeleteInterceptor</c> turns the orphaned row into a
    /// soft delete rather than a DELETE. Whether a device still uses the model is not visible from inside this
    /// aggregate; <c>RemoveDeviceModelCommandValidator</c> checks it.
    /// Requires the manufacturer to have been loaded with its models (<c>GetWithModelsAsync</c>).
    /// </summary>
    public ErrorOr<Deleted> RemoveModel(DeviceModelInternalId id)
    {
        DeviceModel? model = models.Find(candidate => candidate.Id == id);

        if (model is null)
        {
            return Error.NotFound();
        }

        models.Remove(model);

        return Result.Deleted;
    }

    // Error.Validation, so it renders through the path already built for validator errors: one snackbar in Blazor,
    // one ValidationProblem entry on the API. The code is the property name, as MustBeUniqueIn's would be; the
    // metadata names the declared text a presentation layer renders in the caller's culture, and the description
    // is its English default for a caller that renders none.
    private static Error NameInUse() => Error.Validation(
        nameof(DeviceModel.Name), "'Name' is already in use.", ErrorText.Of(ManufacturerErrorKeys.ModelNameInUse));
}

public sealed record ManufacturerId(Guid Value) : IValueObject<Guid>;

// MaxLength: read by CreateManufacturerCommandValidator. The columns are unbounded text today, so these
// are the only limits; widen here and the validator follows.
public sealed record ManufacturerName(string Value) : IValueObject<string>
{
    public const int MaxLength = 200;
}

public sealed record ManufacturerAddress(string Value) : IValueObject<string>
{
    public const int MaxLength = 500;
}
