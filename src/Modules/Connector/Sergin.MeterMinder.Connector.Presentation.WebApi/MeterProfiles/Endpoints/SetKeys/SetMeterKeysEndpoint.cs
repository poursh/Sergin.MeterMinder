using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.SetKeys;

internal class SetMeterKeysEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/meter-profiles/{meterProfileId:guid}/keys", async (
            [FromRoute] Guid meterProfileId, [FromBody] SetMeterKeysModel keys, ISender sender) =>
        {
            ErrorOr<SetMeterKeysCommandResponse> res = await sender.Send(new SetMeterKeysCommand(
                new MeterProfileId(meterProfileId), keys.EncryptionKeyHex, keys.AuthenticationKeyHex, keys.MasterKeyHex));

            return res.ToApiResult();
        });
    }
}
