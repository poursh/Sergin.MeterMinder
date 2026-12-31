using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;

/// <summary>A firmware version's object list as its page shows it.</summary>
/// <param name="Id">The firmware version's id.</param>
/// <param name="Source">Where the list comes from; <see cref="FirmwareObjectListSource.Promoted"/> until it is edited by hand.</param>
/// <param name="PromotedFromProfileId">The device profile it was promoted from; null for a manual list.</param>
/// <param name="PromotedFromDeviceText">DeviceManagement's id text of that device; null for a manual list.</param>
/// <param name="PromotedReadAtUtc">When that device's list was read; null for a manual list.</param>
/// <param name="ChangedAtUtc">When the list last changed: its last edit, else its creation.</param>
/// <param name="Objects">The objects, sorted by class id, then OBIS code.</param>
public sealed record FirmwareObjectListResponse(
    Guid Id,
    FirmwareObjectListSource Source,
    Guid? PromotedFromProfileId,
    string? PromotedFromDeviceText,
    DateTime? PromotedReadAtUtc,
    DateTime ChangedAtUtc,
    IReadOnlyList<CosemObjectRow> Objects);
