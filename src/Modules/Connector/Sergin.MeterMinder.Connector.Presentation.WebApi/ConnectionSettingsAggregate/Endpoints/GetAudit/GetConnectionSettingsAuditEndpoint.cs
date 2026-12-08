using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.GetAudit;

internal class GetConnectionSettingsAuditEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/connection-settings/{connectionSettingsId:guid}/audit", async ([FromRoute] Guid connectionSettingsId, ISender sender) =>
        {
            ErrorOr<AuditInfo> res = await sender.Send(new GetConnectionSettingsAuditQueryCommand(new ConnectionSettingsId(connectionSettingsId)));

            return res.ToApiResult();
        });
    }
}
