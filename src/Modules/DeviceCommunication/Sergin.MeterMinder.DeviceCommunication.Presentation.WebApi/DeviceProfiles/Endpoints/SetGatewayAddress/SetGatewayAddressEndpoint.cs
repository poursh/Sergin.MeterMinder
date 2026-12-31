using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetGatewayAddress;

internal class SetGatewayAddressEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-profiles/{deviceProfileId:guid}/gateway-address", async (
            [FromRoute] Guid deviceProfileId, [FromBody] SetGatewayAddressModel address, ISender sender) =>
        {
            ErrorOr<SetGatewayAddressCommandResponse> res = await sender.Send(new SetGatewayAddressCommand(
                new DeviceProfileId(deviceProfileId), address.NetworkId, address.PhysicalAddressHex));

            return res.ToApiResult();
        });
    }
}
