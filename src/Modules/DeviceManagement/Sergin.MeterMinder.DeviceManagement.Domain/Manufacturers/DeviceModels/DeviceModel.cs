using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

/// <summary>
/// A manufacturer's product line, an entity inside the Manufacturer aggregate. It has no life of its own:
/// <see cref="Manufacturer.AddModel"/> is the only way one comes into being, and there is no repository for it.
/// </summary>
public class DeviceModel : Entity<DeviceModelInternalId>
{
    private readonly List<FirmwareVersion> firmware = [];

    private DeviceModel() { }

    // The owner's id. EF needs it as the foreign key, and the entity knowing which manufacturer it belongs
    // to costs nothing.
    public ManufacturerId ManufacturerId { get; private set; }

    public DeviceModelName Name { get; private set; }

    public DeviceKind Kind { get; private set; }

    public IReadOnlyCollection<FirmwareVersion> Firmware => firmware;

    // internal: Manufacturer.AddModel is the only caller.
    internal static DeviceModel Create(ManufacturerId manufacturerId, DeviceModelName name, DeviceKind kind)
    {
        return new DeviceModel
        {
            Id = new DeviceModelInternalId(Guid.CreateVersion7()),
            ManufacturerId = manufacturerId,
            Name = name,
            Kind = kind
        };
    }

    // internal: Manufacturer.AddFirmware, UpdateFirmware and RemoveFirmware are the only callers; they hold the
    // version-uniqueness invariant.
    internal FirmwareVersion AddFirmware(FirmwareVersionText version, DateOnly? releaseDate, FirmwareVersionNote? note)
    {
        var created = FirmwareVersion.Create(Id, version, releaseDate, note);
        firmware.Add(created);

        return created;
    }

    internal void RemoveFirmware(FirmwareVersion version) => firmware.Remove(version);

    // internal: Manufacturer.RenameModel is the only caller; it holds the name-uniqueness invariant.
    internal void Rename(DeviceModelName name) => Name = name;
}

public sealed record DeviceModelInternalId(Guid Value) : IValueObject<Guid>;

// MaxLength: the one number AddDeviceModelCommandValidator and the generated form's length limit both
// read, so the limit is never repeated as a literal.
public sealed record DeviceModelName(string Value) : IValueObject<string>
{
    public const int MaxLength = 200;
}
