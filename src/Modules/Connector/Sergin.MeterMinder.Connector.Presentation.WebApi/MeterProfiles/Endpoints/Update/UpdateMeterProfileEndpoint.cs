using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.Update;

internal class UpdateMeterProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapPut("/meter-profiles/{meterProfileId:guid}", async (
            [FromRoute] Guid meterProfileId, [FromBody] UpdateMeterProfileModel profile, ISender sender) =>
        {
            ErrorOr<UpdateMeterProfileCommandResponse> res = await sender.Send(new UpdateMeterProfileCommand(
                new MeterProfileId(meterProfileId),
                string.IsNullOrWhiteSpace(profile.LogicalDeviceName) ? null : new LogicalDeviceName(profile.LogicalDeviceName),
                new ConnectionSettingsId(profile.ConnectionSettingsId)));

            return res.ToApiResult();
        });
    }
}
