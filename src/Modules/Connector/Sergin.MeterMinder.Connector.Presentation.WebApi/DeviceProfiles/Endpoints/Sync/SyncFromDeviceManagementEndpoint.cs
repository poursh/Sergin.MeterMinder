using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceProfiles.Endpoints.Sync;

internal class SyncFromDeviceManagementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPost("/device-profiles/sync", async (ISender sender) =>
        {
            ErrorOr<SyncFromDeviceManagementCommandResponse> res = await sender.Send(new SyncFromDeviceManagementCommand());

            return res.ToApiResult();
        });
    }
}
