using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// One page of a device profile's COSEM requests, newest first, and the request the page's current-request card shows:
/// the one the run <c>RunId</c> queued (null while that run has not written it yet), else the newest.
/// <c>Page</c> is 1-based; <c>PageSize</c> is 1 to 50. Requires
/// <c>permission.cn.devices.cosem-read</c>, and the profile's device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record GetCosemRequestsQueryCommand(DeviceProfileId Id, Guid? RunId, int Page, int PageSize = 50)
    : IQuery<CosemRequestsResponse>, IEntityViewQuery<DeviceProfile, DeviceProfileId>;
