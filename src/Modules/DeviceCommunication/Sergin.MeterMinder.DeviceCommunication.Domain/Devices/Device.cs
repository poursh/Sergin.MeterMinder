using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>
/// Device Communication's copy of a DeviceManagement device: its id as people see it and its model. Kept from DM's events, which
/// arrive unordered, so the copy keeps the source time of the event it was last written from and takes only a newer one.
/// </summary>
public sealed class Device
{
    private Device() { }

    public DeviceReference DeviceId { get; private set; } = null!;

    public string DeviceIdText { get; private set; } = string.Empty;

    public DeviceModelReference DeviceModelId { get; private set; } = null!;

    public DateTime SourceOccurredAtUtc { get; private set; }

    public static Device Record(DeviceReference id, string deviceIdText, DeviceModelReference modelId, DateTime occurredOnUtc)
        => new()
        {
            DeviceId = id,
            DeviceIdText = deviceIdText,
            DeviceModelId = modelId,
            SourceOccurredAtUtc = SourceTime.Of(occurredOnUtc),
        };

    /// <summary>Takes the event's values when it is newer than the copy; returns whether it did.</summary>
    public bool Apply(string deviceIdText, DeviceModelReference modelId, DateTime occurredOnUtc)
    {
        DateTime at = SourceTime.Of(occurredOnUtc);

        if (at <= SourceOccurredAtUtc)
        {
            return false;
        }

        DeviceIdText = deviceIdText;
        DeviceModelId = modelId;
        SourceOccurredAtUtc = at;

        return true;
    }
}
