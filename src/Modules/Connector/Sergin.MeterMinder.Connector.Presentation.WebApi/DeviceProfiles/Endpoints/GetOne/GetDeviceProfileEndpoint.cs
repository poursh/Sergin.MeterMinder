using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceProfiles.Endpoints.GetOne;

internal class GetDeviceProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/meter-profiles/{meterProfileId:guid}", async ([FromRoute] Guid meterProfileId, ISender sender) =>
        {
            ErrorOr<DeviceProfileQueryResponse> res = await sender.Send(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(meterProfileId)));

            return res.ToApiResult();
        });
    }
}
