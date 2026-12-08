using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.OpenMissing;

internal class OpenMissingMeterProfilesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPost("/meter-profiles/open-missing", async (ISender sender) =>
        {
            ErrorOr<OpenMissingMeterProfilesCommandResponse> res = await sender.Send(new OpenMissingMeterProfilesCommand());

            return res.ToApiResult();
        });
    }
}
