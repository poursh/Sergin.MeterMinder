using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.Update;

internal class UpdateConnectionProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/connection-profiles/{connectionProfileId:guid}", async (
            [FromRoute] Guid connectionProfileId, [FromBody] UpdateConnectionProfileModel settings, ISender sender) =>
        {
            ErrorOr<UpdateConnectionProfileCommandResponse> res = await sender.Send(new UpdateConnectionProfileCommand(
                new ConnectionProfileId(connectionProfileId),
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
        });
    }
}
