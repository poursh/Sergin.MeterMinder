using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The object list a device profile's meter reported in its association, as stored by the last successful Discover, and how it
/// compares with the list of the firmware the device expects.
/// Requires <c>permission.dc.devices.cosem-read</c>, and the profile's device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record GetCosemObjectListQueryCommand(DeviceProfileId Id)
    : IQuery<CosemObjectListResponse>, IEntityViewQuery<DeviceProfile, DeviceProfileId>;

/// <summary>
/// The stored objects, ordered by class id then OBIS, and when the meter's list was last read successfully. <c>ReadAtUtc</c> is
/// null when it never was; a time with no objects is a meter that listed nothing.
/// </summary>
public sealed record CosemObjectListResponse(
    DateTime? ReadAtUtc, IReadOnlyList<CosemDiscoveredObject> Objects, FirmwareComparisonView Firmware);

/// <summary>The stored list against the expected firmware's, and whether it may become that firmware's list.</summary>
/// <param name="FirmwareVersionId">The firmware the device expects; null when it expects none or that copy is missing or removed.</param>
/// <param name="Version">That firmware's version text; null with it.</param>
/// <param name="ReportedFirmware">The firmware the meter last reported; null until it did.</param>
/// <param name="ReadFirmware">The firmware the stored list was read under; null when that is not known.</param>
/// <param name="Objects">The firmware's list, sorted by class id, then OBIS code; null when it has none.</param>
/// <param name="Comparison">The state the device profile list shows, and the differences behind it.</param>
/// <param name="PromoteBlock">Why the stored list may not become the firmware's; <see cref="PromoteBlock.None"/> when it may.</param>
public sealed record FirmwareComparisonView(
    Guid? FirmwareVersionId,
    string? Version,
    string? ReportedFirmware,
    string? ReadFirmware,
    IReadOnlyList<CosemObjectRow>? Objects,
    ObjectListComparison Comparison,
    PromoteBlock PromoteBlock);
