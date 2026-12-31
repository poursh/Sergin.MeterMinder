using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.Create;

internal class CreateConnectionProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder
            .MapPost("/connection-profiles", async ([FromBody] NewConnectionProfileModel settings, ISender sender) =>
            {
                ErrorOr<CreateConnectionProfileCommandResponse> res = await sender.Send(new CreateConnectionProfileCommand(
                    new ConnectionProfileName(settings.Name),
                    new ClientSap(settings.ClientSap),
                    new ClientSystemTitle(settings.ClientSystemTitle),
                    new SecurityPolicy(settings.SecurityPolicy),
                    new TimeoutSeconds(settings.ResponseTimeout),
                    new MaxPduSize(settings.MaxPduSize),
                    settings.IsDefault,
                    settings.MaxParallelAssociations,
                    settings.ClockTimeZone));

                return res.ToApiResult();
            })
            .Produces<CreateConnectionProfileCommandResponse>();
    }
}
