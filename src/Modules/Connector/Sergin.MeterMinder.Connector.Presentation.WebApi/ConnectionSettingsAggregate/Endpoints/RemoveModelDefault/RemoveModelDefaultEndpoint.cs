using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.RemoveModelDefault;

internal class RemoveModelDefaultEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapDelete("/connection-settings/{connectionSettingsId:guid}/models/{deviceModelId:guid}", async (
            [FromRoute] Guid connectionSettingsId, [FromRoute] Guid deviceModelId, ISender sender) =>
        {
            ErrorOr<RemoveModelDefaultCommandResponse> res = await sender.Send(
                new RemoveModelDefaultCommand(new ConnectionSettingsId(connectionSettingsId), new DeviceModelReference(deviceModelId)));

            return res.ToApiResult();
        });
    }
}
