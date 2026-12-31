using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>A live profile's stored object list and its expected firmware's, read in one statement; nothing judged yet.</summary>
/// <param name="ReadAtUtc">When the meter's list was last read successfully; null when it never was.</param>
/// <param name="ReadFirmware">The firmware it was read under; null when that is not known.</param>
/// <param name="ReportedFirmware">The firmware the meter last reported.</param>
/// <param name="FirmwareVersionId">The expected firmware, when its copy is live.</param>
/// <param name="Version">The expected firmware's version text, when its copy is live.</param>
/// <param name="Objects">The meter's objects, ordered by class id then OBIS.</param>
/// <param name="FirmwareObjects">The expected firmware's list, in the same order; null when it has none.</param>
public sealed record CosemObjectListRow(
    DateTime? ReadAtUtc,
    string? ReadFirmware,
    string? ReportedFirmware,
    Guid? FirmwareVersionId,
    string? Version,
    IReadOnlyList<CosemDiscoveredObject> Objects,
    IReadOnlyList<CosemObjectRow>? FirmwareObjects);
