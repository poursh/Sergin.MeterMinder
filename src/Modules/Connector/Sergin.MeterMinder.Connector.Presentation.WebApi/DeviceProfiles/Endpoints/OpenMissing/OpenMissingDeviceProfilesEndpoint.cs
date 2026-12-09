using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceProfiles.Endpoints.OpenMissing;

internal class OpenMissingDeviceProfilesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPost("/device-profiles/open-missing", async (ISender sender) =>
        {
            ErrorOr<OpenMissingDeviceProfilesCommandResponse> res = await sender.Send(new OpenMissingDeviceProfilesCommand());

            return res.ToApiResult();
        });
    }
}
