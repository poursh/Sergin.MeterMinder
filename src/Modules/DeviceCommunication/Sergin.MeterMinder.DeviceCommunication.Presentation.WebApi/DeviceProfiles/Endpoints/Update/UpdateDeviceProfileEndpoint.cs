using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.Update;

internal class UpdateDeviceProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-profiles/{deviceProfileId:guid}", async (
            [FromRoute] Guid deviceProfileId, [FromBody] UpdateDeviceProfileModel profile, ISender sender) =>
        {
            ErrorOr<UpdateDeviceProfileCommandResponse> res = await sender.Send(new UpdateDeviceProfileCommand(
                new DeviceProfileId(deviceProfileId),
                string.IsNullOrWhiteSpace(profile.LogicalDeviceName) ? null : new LogicalDeviceName(profile.LogicalDeviceName),
                profile.SystemTitleHex,
                profile.ConnectionProfileId is { } connectionProfileId ? new ConnectionProfileId(connectionProfileId) : null));

            return res.ToApiResult();
        });
    }
}
