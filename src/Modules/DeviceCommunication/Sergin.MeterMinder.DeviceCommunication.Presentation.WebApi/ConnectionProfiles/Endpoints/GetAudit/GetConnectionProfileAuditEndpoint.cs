using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.GetAudit;

internal class GetConnectionProfileAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/connection-profiles/{connectionProfileId:guid}/audit", async ([FromRoute] Guid connectionProfileId, ISender sender) =>
        {
            ErrorOr<AuditInfo> res = await sender.Send(new GetConnectionProfileAuditQueryCommand(new ConnectionProfileId(connectionProfileId)));

            return res.ToApiResult();
        });
    }
}
