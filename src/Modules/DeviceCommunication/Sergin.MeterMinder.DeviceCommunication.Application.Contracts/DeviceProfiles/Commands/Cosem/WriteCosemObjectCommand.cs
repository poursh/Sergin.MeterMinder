using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Sets a COSEM attribute or calls a method on a meter: a Set or Action entry of the device standard's catalog, named by its
/// key. <see cref="Clock"/> is the value of an entry that takes an entered clock value, and must be null for every other
/// entry. <see cref="Value"/> is the text of a typed value (an entry of kind <c>TypedValue</c>) or the JSON of a shaped one
/// (<c>Shaped</c>, see <c>CosemShapeWriter</c>), and must be null otherwise. <see cref="ConfirmedName"/> is the device's logical
/// name as the operator typed it, needed for a strong entry alone.
/// A command is stored with its task, so a <see cref="Value"/> with a secret comes protected (<c>ICosemValueProtector</c>), with
/// <see cref="ValueIsProtected"/> true, and is refused otherwise. A task on one device profile, at most one unfinished per profile. Requires
/// <c>permission.dc.devices.cosem-write</c>, and the device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record WriteCosemObjectCommand(
    DeviceProfileId Id, string CatalogEntry, CosemClockValue? Clock, string? Value = null, string? ConfirmedName = null,
    bool ValueIsProtected = false)
    : ITaskCommand<DeviceProfile, DeviceProfileId>;
