using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceProfiles.Endpoints.Update;

internal class UpdateDeviceProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/meter-profiles/{meterProfileId:guid}", async (
            [FromRoute] Guid meterProfileId, [FromBody] UpdateDeviceProfileModel profile, ISender sender) =>
        {
            ErrorOr<UpdateDeviceProfileCommandResponse> res = await sender.Send(new UpdateDeviceProfileCommand(
                new DeviceProfileId(meterProfileId),
                string.IsNullOrWhiteSpace(profile.LogicalDeviceName) ? null : new LogicalDeviceName(profile.LogicalDeviceName),
                new ConnectionProfileId(profile.ConnectionProfileId)));

            return res.ToApiResult();
        });
    }
}
