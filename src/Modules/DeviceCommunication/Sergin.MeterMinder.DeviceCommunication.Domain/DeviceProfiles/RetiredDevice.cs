namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>
/// A tombstone: DeviceManagement deleted this device. Device events arrive unordered, so a delete can overtake its create;
/// the tombstone is what stops that late create from opening a profile for a device already gone. Device ids are Guid v7
/// and never reused, so a tombstone is kept for good.
/// </summary>
public sealed class RetiredDevice
{
    private RetiredDevice() { }

    public DeviceReference DeviceId { get; private set; }

    public static RetiredDevice Of(DeviceReference deviceId) => new() { DeviceId = deviceId };
}
