using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.ClearConnectionProfile;

internal class ClearDeviceConnectionProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/device-profiles/{deviceProfileId:guid}/connection-profile", async (
            [FromRoute] Guid deviceProfileId, ISender sender) =>
        {
            ErrorOr<ClearDeviceConnectionProfileCommandResponse> res =
                await sender.Send(new ClearDeviceConnectionProfileCommand(new DeviceProfileId(deviceProfileId)));

            return res.ToApiResult();
        });
    }
}
