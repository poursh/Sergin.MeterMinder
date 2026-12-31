using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetAudit;

internal class GetDeviceModelProfileAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/device-model-profiles/{deviceModelProfileId:guid}/audit", async ([FromRoute] Guid deviceModelProfileId, ISender sender) =>
        {
            ErrorOr<AuditInfo> res =
                await sender.Send(new GetDeviceModelProfileAuditQueryCommand(new DeviceModelProfileId(deviceModelProfileId)));

            return res.ToApiResult();
        });
    }
}
