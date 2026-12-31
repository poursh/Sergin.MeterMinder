using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>
/// Device Communication's copy of a DeviceManagement device model: its name and its manufacturer. A newer event wins; a removed
/// model keeps its row as a tombstone (<see cref="RemovedAtUtc"/>) and takes no later change, since model ids are never
/// reused and a late add or rename must not bring it back.
/// </summary>
public sealed class DeviceModel
{
    private DeviceModel() { }

    public DeviceModelReference DeviceModelId { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;

    public ManufacturerReference ManufacturerId { get; private set; } = null!;

    public DeviceKind Kind { get; private set; }

    public DateTime? RemovedAtUtc { get; private set; }

    public DateTime SourceOccurredAtUtc { get; private set; }

    public static DeviceModel Record(
        DeviceModelReference id, string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc, DeviceKind kind)
        => new()
        {
            DeviceModelId = id,
            Name = name,
            ManufacturerId = manufacturerId,
            Kind = kind,
            SourceOccurredAtUtc = SourceTime.Of(occurredOnUtc),
        };

    /// <summary>A tombstone for a model never copied. The remove event says no kind, so it is recorded as a meter model.</summary>
    public static DeviceModel RecordRemoved(DeviceModelReference id, string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc)
    {
        DeviceModel model = Record(id, name, manufacturerId, occurredOnUtc, DeviceKind.Meter);
        model.RemovedAtUtc = model.SourceOccurredAtUtc;

        return model;
    }

    /// <summary>Takes the event's values when the model is not removed and the event is newer; returns whether it did.</summary>
    public bool Apply(string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc)
    {
        DateTime at = SourceTime.Of(occurredOnUtc);

        if (RemovedAtUtc is not null || at <= SourceOccurredAtUtc)
        {
            return false;
        }

        Name = name;
        ManufacturerId = manufacturerId;
        SourceOccurredAtUtc = at;

        return true;
    }

    /// <summary>
    /// Takes the model's kind whatever its source time: a model never changes kind in DM, but a copy opened by an event that
    /// carries none (a rename that overtook the add), or written before the kind was copied, says Meter. Returns whether it
    /// changed; a removed model keeps its own.
    /// </summary>
    public bool TakeKind(DeviceKind kind)
    {
        if (RemovedAtUtc is not null || kind == Kind)
        {
            return false;
        }

        Kind = kind;

        return true;
    }

    /// <summary>
    /// Marks the model removed whatever the event's time: a remove is final in DM, so an older remove still wins over a
    /// newer rename. Returns false only when the model was already removed.
    /// </summary>
    public bool MarkRemoved(DateTime occurredOnUtc)
    {
        if (RemovedAtUtc is not null)
        {
            return false;
        }

        DateTime at = SourceTime.Of(occurredOnUtc);
        RemovedAtUtc = at;
        SourceOccurredAtUtc = at;

        return true;
    }
}
