using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetPassword;

internal class SetDevicePasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-profiles/{deviceProfileId:guid}/password", async (
            [FromRoute] Guid deviceProfileId, [FromBody] SetDevicePasswordModel model, ISender sender) =>
        {
            ErrorOr<SetDevicePasswordCommandResponse> res =
                await sender.Send(new SetDevicePasswordCommand(new DeviceProfileId(deviceProfileId), model.Password));

            return res.ToApiResult();
        });
    }
}
