using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetKeys;

internal class SetDeviceKeysEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-profiles/{deviceProfileId:guid}/keys", async (
            [FromRoute] Guid deviceProfileId, [FromBody] SetDeviceKeysModel keys, ISender sender) =>
        {
            ErrorOr<SetDeviceKeysCommandResponse> res = await sender.Send(new SetDeviceKeysCommand(
                new DeviceProfileId(deviceProfileId), keys.EncryptionKeyHex, keys.AuthenticationKeyHex, keys.MasterKeyHex));

            return res.ToApiResult();
        });
    }
}
