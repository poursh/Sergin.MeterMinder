using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetPassword;

internal class SetDefaultPasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-model-profiles/{deviceModelProfileId:guid}/password", async (
            [FromRoute] Guid deviceModelProfileId, [FromBody] SetDefaultPasswordModel model, ISender sender) =>
        {
            ErrorOr<SetDefaultPasswordCommandResponse> res =
                await sender.Send(new SetDefaultPasswordCommand(new DeviceModelProfileId(deviceModelProfileId), model.Password));

            return res.ToApiResult();
        });
    }
}
