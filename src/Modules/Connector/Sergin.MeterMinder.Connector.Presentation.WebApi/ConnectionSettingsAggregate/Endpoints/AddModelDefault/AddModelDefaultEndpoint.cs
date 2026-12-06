using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.AddModelDefault;

internal class AddModelDefaultEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/connection-settings/{connectionSettingsId:guid}/models/{deviceModelId:guid}", async (
            [FromRoute] Guid connectionSettingsId, [FromRoute] Guid deviceModelId, ISender sender) =>
        {
            ErrorOr<AddModelDefaultCommandResponse> res = await sender.Send(
                new AddModelDefaultCommand(new ConnectionSettingsId(connectionSettingsId), new DeviceModelReference(deviceModelId)));

            return res.ToApiResult();
        });
    }
}
