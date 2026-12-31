namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemObjects;

/// <summary>
/// A row of <c>dc.device_object_list_read</c>: a device profile's last successful <c>object_list</c> read, and its last failed
/// automatic one. Persistence only, like <see cref="CosemObjectRecord"/>. It tells a meter that listed nothing from one never
/// read. Its own table, since columns on <c>dc.device_profile</c> would move that record's row version.
/// </summary>
internal sealed class DeviceObjectListReadRecord
{
    public Guid DeviceProfileId { get; set; }

    /// <summary>When the stored rows were read; null while no read succeeded.</summary>
    public DateTime? ReadAtUtc { get; set; }

    public int? ObjectCount { get; set; }

    /// <summary>The firmware the meter reported on the connection that read the rows; null when it is not known.</summary>
    public string? Firmware { get; set; }

    /// <summary>The firmware the last failed automatic read ran under.</summary>
    public string? FailedFirmware { get; set; }

    public DateTime? FailedAtUtc { get; set; }
}
