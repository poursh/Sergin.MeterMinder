using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>
/// Device Communication's copy of a DeviceManagement firmware version: the model it belongs to and its version text. A newer event
/// wins; a removed version keeps its row as a tombstone (<see cref="RemovedAtUtc"/>) and takes no later change, since
/// version ids are never reused and a late add or update must not bring it back.
/// </summary>
public sealed class FirmwareVersion
{
    private FirmwareVersion() { }

    public FirmwareVersionReference FirmwareVersionId { get; private set; } = null!;

    public DeviceModelReference DeviceModelId { get; private set; } = null!;

    public string Version { get; private set; } = string.Empty;

    public DateTime? RemovedAtUtc { get; private set; }

    public DateTime SourceOccurredAtUtc { get; private set; }

    public static FirmwareVersion Record(FirmwareVersionReference id, DeviceModelReference modelId, string version, DateTime occurredOnUtc)
        => new()
        {
            FirmwareVersionId = id,
            DeviceModelId = modelId,
            Version = version,
            SourceOccurredAtUtc = SourceTime.Of(occurredOnUtc),
        };

    public static FirmwareVersion RecordRemoved(FirmwareVersionReference id, DeviceModelReference modelId, DateTime occurredOnUtc)
    {
        FirmwareVersion firmware = Record(id, modelId, string.Empty, occurredOnUtc);
        firmware.RemovedAtUtc = firmware.SourceOccurredAtUtc;

        return firmware;
    }

    /// <summary>Takes the event's values when the version is not removed and the event is newer; returns whether it did.</summary>
    public bool Apply(DeviceModelReference modelId, string version, DateTime occurredOnUtc)
    {
        DateTime at = SourceTime.Of(occurredOnUtc);

        if (RemovedAtUtc is not null || at <= SourceOccurredAtUtc)
        {
            return false;
        }

        DeviceModelId = modelId;
        Version = version;
        SourceOccurredAtUtc = at;

        return true;
    }

    /// <summary>
    /// Marks the version removed whatever the event's time: a remove is final in DM, so an older remove still wins over a
    /// newer update. Returns false only when the version was already removed.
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

/// <summary>DeviceManagement's firmware version id. The Connector never reads <c>dm</c>; the id arrives on its events.</summary>
public sealed record FirmwareVersionReference(Guid Value) : IValueObject<Guid>;
