using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;

/// <summary>Reads what a device's meter listed, to be promoted to its firmware's list.</summary>
public interface IDeviceObjectListReader
{
    /// <summary>
    /// The live profile's last successful object list read and its rows, in one SQL statement: a Discover that commits meanwhile
    /// changes both or neither. A profile that is not live answers as one never read.
    /// </summary>
    Task<DeviceObjectList> GetAsync(DeviceProfileId id, CancellationToken cancellationToken = default);
}

/// <summary>What a meter listed.</summary>
/// <param name="ReadAtUtc">When it was read; null when no read succeeded.</param>
/// <param name="Firmware">The firmware the meter reported on the connection that read it; null when that is not known.</param>
/// <param name="Objects">The rows, an object at most once, sorted by class id, then OBIS code.</param>
public sealed record DeviceObjectList(DateTime? ReadAtUtc, string? Firmware, IReadOnlyList<CosemObjectRow> Objects);
