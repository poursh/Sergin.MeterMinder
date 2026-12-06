using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.GetOne;

internal class GetConnectionSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/connection-settings/{connectionSettingsId:guid}", async ([FromRoute] Guid connectionSettingsId, ISender sender) =>
        {
            ErrorOr<ConnectionSettingsQueryResponse> res = await sender.Send(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(connectionSettingsId)));

            return res.ToApiResult();
        });
    }
}
