using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Sets a COSEM attribute or calls a method on a meter: a Set or Action entry of the device standard's catalog, named by its
/// key. <see cref="Clock"/> is the value of an entry that takes an entered clock value, and must be null for every other
/// entry. <see cref="Value"/> is the text of a typed value (an entry of kind <c>TypedValue</c>), and must be
/// null otherwise. A task on one device profile, at most one unfinished per profile. Requires
/// <c>permission.cn.devices.cosem-write</c>, and the device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record WriteCosemObjectCommand(DeviceProfileId Id, string CatalogEntry, CosemClockValue? Clock, string? Value = null)
    : ITaskCommand<DeviceProfile, DeviceProfileId>;
