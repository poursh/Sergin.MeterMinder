using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Delete;

internal class DeleteConnectionSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/connection-settings/{connectionSettingsId:guid}", async ([FromRoute] Guid connectionSettingsId, ISender sender) =>
        {
            ErrorOr<DeleteConnectionSettingsCommandResponse> res = await sender.Send(new DeleteConnectionSettingsCommand(new ConnectionSettingsId(connectionSettingsId)));

            return res.ToApiResult();
        });
    }
}
