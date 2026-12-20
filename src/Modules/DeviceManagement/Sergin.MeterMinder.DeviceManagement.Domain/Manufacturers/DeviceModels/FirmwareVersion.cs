using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

/// <summary>
/// A firmware version of a device model, an entity inside the Manufacturer aggregate, owned by a
/// <see cref="DeviceModel"/>. It has no life of its own: <see cref="Manufacturer.AddFirmware"/> is the only way one
/// comes into being, and there is no repository for it.
/// </summary>
public class FirmwareVersion : Entity<FirmwareVersionId>
{
    private FirmwareVersion() { }

    // The owner's id. EF needs it as the foreign key.
    public DeviceModelInternalId DeviceModelId { get; private set; }

    public FirmwareVersionText Version { get; private set; }

    public DateOnly? ReleaseDate { get; private set; }

    public FirmwareVersionNote? Note { get; private set; }

    // internal: Manufacturer.AddFirmware is the only caller; it holds the uniqueness invariant.
    internal static FirmwareVersion Create(
        DeviceModelInternalId deviceModelId, FirmwareVersionText version, DateOnly? releaseDate, FirmwareVersionNote? note)
    {
        return new FirmwareVersion
        {
            Id = new FirmwareVersionId(Guid.CreateVersion7()),
            DeviceModelId = deviceModelId,
            Version = version,
            ReleaseDate = releaseDate,
            Note = note
        };
    }

    // internal: Manufacturer.UpdateFirmware is the only caller; it holds the uniqueness invariant.
    internal void Update(FirmwareVersionText version, DateOnly? releaseDate, FirmwareVersionNote? note)
    {
        Version = version;
        ReleaseDate = releaseDate;
        Note = note;
    }
}

public sealed record FirmwareVersionId(Guid Value) : IValueObject<Guid>;

// MaxLength: read by the firmware command validators. Compared after trimming, so the limit is on the stored text.
public sealed record FirmwareVersionText(string Value) : IValueObject<string>
{
    public const int MaxLength = 100;
}

public sealed record FirmwareVersionNote(string Value) : IValueObject<string>
{
    public const int MaxLength = 500;
}
