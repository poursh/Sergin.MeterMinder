using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.Delete;

internal class DeleteConnectionProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/connection-profiles/{connectionProfileId:guid}", async ([FromRoute] Guid connectionProfileId, ISender sender) =>
        {
            ErrorOr<DeleteConnectionProfileCommandResponse> res = await sender.Send(new DeleteConnectionProfileCommand(new ConnectionProfileId(connectionProfileId)));

            return res.ToApiResult();
        });
    }
}
