using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.GetAudit;

internal class GetDeviceProfileAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/device-profiles/{deviceProfileId:guid}/audit", async ([FromRoute] Guid deviceProfileId, ISender sender) =>
        {
            ErrorOr<AuditInfo> res = await sender.Send(new GetDeviceProfileAuditQueryCommand(new DeviceProfileId(deviceProfileId)));

            return res.ToApiResult();
        });
    }
}
