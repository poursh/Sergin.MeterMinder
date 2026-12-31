using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetKeys;

internal class SetDefaultKeysEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/device-model-profiles/{deviceModelProfileId:guid}/keys", async (
            [FromRoute] Guid deviceModelProfileId, [FromBody] SetDefaultKeysModel keys, ISender sender) =>
        {
            ErrorOr<SetDefaultKeysCommandResponse> res = await sender.Send(new SetDefaultKeysCommand(
                new DeviceModelProfileId(deviceModelProfileId), keys.EncryptionKeyHex, keys.AuthenticationKeyHex, keys.MasterKeyHex));

            return res.ToApiResult();
        });
    }
}
