using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.ClearPassword;

internal class ClearDevicePasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/device-profiles/{deviceProfileId:guid}/password", async (
            [FromRoute] Guid deviceProfileId, ISender sender) =>
        {
            ErrorOr<ClearDevicePasswordCommandResponse> res =
                await sender.Send(new ClearDevicePasswordCommand(new DeviceProfileId(deviceProfileId)));

            return res.ToApiResult();
        });
    }
}
