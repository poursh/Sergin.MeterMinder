using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.RemoveModelDefault;

internal class RemoveModelDefaultEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/connection-profiles/{connectionProfileId:guid}/models/{deviceModelId:guid}", async (
            [FromRoute] Guid connectionProfileId, [FromRoute] Guid deviceModelId, ISender sender) =>
        {
            ErrorOr<RemoveModelDefaultCommandResponse> res = await sender.Send(
                new RemoveModelDefaultCommand(new ConnectionProfileId(connectionProfileId), new DeviceModelReference(deviceModelId)));

            return res.ToApiResult();
        });
    }
}
