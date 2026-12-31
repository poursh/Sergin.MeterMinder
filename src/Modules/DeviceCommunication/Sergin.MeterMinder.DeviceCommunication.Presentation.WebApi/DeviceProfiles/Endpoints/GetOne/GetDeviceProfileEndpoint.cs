using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.GetOne;

internal class GetDeviceProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/device-profiles/{deviceProfileId:guid}", async ([FromRoute] Guid deviceProfileId, ISender sender) =>
        {
            ErrorOr<DeviceProfileQueryResponse> res = await sender.Send(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(deviceProfileId)));

            return res.ToApiResult();
        });
    }
}
