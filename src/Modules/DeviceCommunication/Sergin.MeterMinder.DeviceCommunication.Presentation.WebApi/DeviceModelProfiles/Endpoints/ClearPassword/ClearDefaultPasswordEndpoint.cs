using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.ClearPassword;

internal class ClearDefaultPasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/device-model-profiles/{deviceModelProfileId:guid}/password", async (
            [FromRoute] Guid deviceModelProfileId, ISender sender) =>
        {
            ErrorOr<ClearDefaultPasswordCommandResponse> res =
                await sender.Send(new ClearDefaultPasswordCommand(new DeviceModelProfileId(deviceModelProfileId)));

            return res.ToApiResult();
        });
    }
}
