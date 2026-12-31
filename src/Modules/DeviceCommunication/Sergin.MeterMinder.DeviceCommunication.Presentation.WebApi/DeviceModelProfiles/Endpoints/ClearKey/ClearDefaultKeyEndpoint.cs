using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.ClearKey;

internal class ClearDefaultKeyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/device-model-profiles/{deviceModelProfileId:guid}/keys/{key}", async (
            [FromRoute] Guid deviceModelProfileId, [FromRoute] DeviceKeyKind key, ISender sender) =>
        {
            ErrorOr<ClearDefaultKeyCommandResponse> res =
                await sender.Send(new ClearDefaultKeyCommand(new DeviceModelProfileId(deviceModelProfileId), key));

            return res.ToApiResult();
        });
    }
}
