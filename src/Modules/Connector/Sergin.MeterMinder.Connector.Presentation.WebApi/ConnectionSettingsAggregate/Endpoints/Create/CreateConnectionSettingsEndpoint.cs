using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Create;

internal class CreateConnectionSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder
            .MapPost("/connection-settings", async ([FromBody] NewConnectionSettingsModel settings, ISender sender) =>
            {
                ErrorOr<CreateConnectionSettingsCommandResponse> res = await sender.Send(new CreateConnectionSettingsCommand(
                    new ConnectionSettingsName(settings.Name),
                    new ClientSap(settings.ClientSap),
                    new ClientSystemTitle(settings.ClientSystemTitle),
                    new SecurityPolicy(settings.SecurityPolicy),
                    new TimeoutSeconds(settings.ResponseTimeout),
                    new MaxPduSize(settings.MaxPduSize),
                    settings.IsDefault));

                return res.ToApiResult();
            })
            .Produces<CreateConnectionSettingsCommandResponse>();
    }
}
