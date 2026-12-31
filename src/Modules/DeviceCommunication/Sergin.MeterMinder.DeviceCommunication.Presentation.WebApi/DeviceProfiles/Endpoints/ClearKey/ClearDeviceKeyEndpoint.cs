using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.ClearKey;

internal class ClearDeviceKeyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/device-profiles/{deviceProfileId:guid}/keys/{key}", async (
            [FromRoute] Guid deviceProfileId, [FromRoute] DeviceKeyKind key, ISender sender) =>
        {
            ErrorOr<ClearDeviceKeyCommandResponse> res = await sender.Send(new ClearDeviceKeyCommand(new DeviceProfileId(deviceProfileId), key));

            return res.ToApiResult();
        });
    }
}
