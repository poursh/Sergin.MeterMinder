using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.GetAudit;

internal class GetMeterProfileAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/meter-profiles/{meterProfileId:guid}/audit", async ([FromRoute] Guid meterProfileId, ISender sender) =>
        {
            ErrorOr<AuditInfo> res = await sender.Send(new GetMeterProfileAuditQueryCommand(new MeterProfileId(meterProfileId)));

            return res.ToApiResult();
        });
    }
}
