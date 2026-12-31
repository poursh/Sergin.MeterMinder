using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.ConnectionProfiles.Endpoints.GetOne;

internal class GetConnectionProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/connection-profiles/{connectionProfileId:guid}", async ([FromRoute] Guid connectionProfileId, ISender sender) =>
        {
            ErrorOr<ConnectionProfileQueryResponse> res = await sender.Send(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(connectionProfileId)));

            return res.ToApiResult();
        });
    }
}
