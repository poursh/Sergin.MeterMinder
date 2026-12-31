namespace Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

/// <summary>
/// How the objects a meter listed compare with its expected firmware's list, decided in this order. Only
/// <see cref="Differs"/> is flagged. Never stored: the SQL of the device profile query answers these names, and
/// <see cref="ObjectListComparison"/> is the same rule in C#.
/// </summary>
public enum ObjectListState
{
    /// <summary>No firmware is expected, its copy is missing or removed, or it has no object list.</summary>
    NoFirmwareList,

    /// <summary>The meter's object list was never read successfully.</summary>
    NotDiscovered,

    /// <summary>Both lists hold the same objects in the same versions.</summary>
    Matches,

    /// <summary>An object is missing, extra, or there in another version.</summary>
    Differs,
}
