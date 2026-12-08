using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Update;

internal class UpdateConnectionSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/connection-settings/{connectionSettingsId:guid}", async (
            [FromRoute] Guid connectionSettingsId, [FromBody] UpdateConnectionSettingsModel settings, ISender sender) =>
        {
            ErrorOr<UpdateConnectionSettingsCommandResponse> res = await sender.Send(new UpdateConnectionSettingsCommand(
                new ConnectionSettingsId(connectionSettingsId),
                new ConnectionSettingsName(settings.Name),
                new ClientSap(settings.ClientSap),
                new ClientSystemTitle(settings.ClientSystemTitle),
                new SecurityPolicy(settings.SecurityPolicy),
                new TimeoutSeconds(settings.ResponseTimeout),
                new MaxPduSize(settings.MaxPduSize),
                settings.IsDefault));

            return res.ToApiResult();
        });
    }
}
