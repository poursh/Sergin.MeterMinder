using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Reads one COSEM attribute from a meter: a Get entry of the device standard's catalog, named by its key. A task on one
/// device profile, at most one unfinished per profile; the Connector that holds the meter's connection sends it. Requires
/// <c>permission.cn.devices.cosem-read</c>, and the device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record ReadCosemObjectCommand(DeviceProfileId Id, string CatalogEntry) : ITaskCommand<DeviceProfile, DeviceProfileId>;
