using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.GetOne;

internal class GetMeterProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder.MapGet("/meter-profiles/{meterProfileId:guid}", async ([FromRoute] Guid meterProfileId, ISender sender) =>
        {
            ErrorOr<MeterProfileQueryResponse> res = await sender.Send(new GetMeterProfileByIdQueryCommand(new MeterProfileId(meterProfileId)));

            return res.ToApiResult();
        });
    }
}
