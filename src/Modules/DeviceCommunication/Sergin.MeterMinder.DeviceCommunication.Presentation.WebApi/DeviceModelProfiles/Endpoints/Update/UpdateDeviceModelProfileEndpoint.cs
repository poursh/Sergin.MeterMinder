using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.Update;

internal class UpdateDeviceModelProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-model-profiles/{deviceModelProfileId:guid}", async (
            [FromRoute] Guid deviceModelProfileId, [FromBody] UpdateDeviceModelProfileModel profile, ISender sender) =>
        {
            ErrorOr<UpdateDeviceModelProfileCommandResponse> res = await sender.Send(new UpdateDeviceModelProfileCommand(
                new DeviceModelProfileId(deviceModelProfileId),
                profile.Standard,
                profile.ConnectionProfileId is { } connectionProfileId ? new ConnectionProfileId(connectionProfileId) : null));

            return res.ToApiResult();
        });
    }
}
