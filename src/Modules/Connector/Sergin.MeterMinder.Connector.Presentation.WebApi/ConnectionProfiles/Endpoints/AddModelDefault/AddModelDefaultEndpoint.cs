using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.AddModelDefault;

internal class AddModelDefaultEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/connection-profiles/{connectionProfileId:guid}/models/{deviceModelId:guid}", async (
            [FromRoute] Guid connectionProfileId, [FromRoute] Guid deviceModelId, ISender sender) =>
        {
            ErrorOr<AddModelDefaultCommandResponse> res = await sender.Send(
                new AddModelDefaultCommand(new ConnectionProfileId(connectionProfileId), new DeviceModelReference(deviceModelId)));

            return res.ToApiResult();
        });
    }
}
