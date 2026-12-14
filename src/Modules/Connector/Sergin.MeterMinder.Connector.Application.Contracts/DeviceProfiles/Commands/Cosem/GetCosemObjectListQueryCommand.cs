using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The object list a device profile's meter reported in its association, as stored by the last successful Discover.
/// Requires <c>permission.cn.devices.cosem-read</c>, and the profile's device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record GetCosemObjectListQueryCommand(DeviceProfileId Id)
    : IQuery<CosemObjectListResponse>, IEntityViewQuery<DeviceProfile, DeviceProfileId>;

/// <summary>
/// The stored objects, ordered by class id then OBIS, and when they were read. <c>ReadAtUtc</c> is null and <c>Objects</c> empty
/// when nothing is stored.
/// </summary>
public sealed record CosemObjectListResponse(DateTime? ReadAtUtc, IReadOnlyList<CosemDiscoveredObject> Objects);
