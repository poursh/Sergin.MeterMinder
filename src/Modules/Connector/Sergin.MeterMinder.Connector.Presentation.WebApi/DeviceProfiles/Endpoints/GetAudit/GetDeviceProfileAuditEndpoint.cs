using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceProfiles.Endpoints.GetAudit;

internal class GetDeviceProfileAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/meter-profiles/{meterProfileId:guid}/audit", async ([FromRoute] Guid meterProfileId, ISender sender) =>
        {
            ErrorOr<AuditInfo> res = await sender.Send(new GetDeviceProfileAuditQueryCommand(new DeviceProfileId(meterProfileId)));

            return res.ToApiResult();
        });
    }
}
