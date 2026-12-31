using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetOne;

internal class GetDeviceModelProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/device-model-profiles/{deviceModelProfileId:guid}", async ([FromRoute] Guid deviceModelProfileId, ISender sender) =>
        {
            ErrorOr<DeviceModelProfileQueryResponse> res =
                await sender.Send(new GetDeviceModelProfileByIdQueryCommand(new DeviceModelProfileId(deviceModelProfileId)));

            return res.ToApiResult();
        });
    }
}
