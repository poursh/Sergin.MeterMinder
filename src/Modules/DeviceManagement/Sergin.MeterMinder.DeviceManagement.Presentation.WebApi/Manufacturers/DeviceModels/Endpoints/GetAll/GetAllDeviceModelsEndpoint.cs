using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Presentation.WebApi.Endpoints.Results;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.GetAll;

internal class GetAllDeviceModelsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder routeBuilder)
    {
        routeBuilder
            .MapGet("/device-models", async ([AsParameters] ListQueryRequestModel request, ISender sender) =>
            {
                ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>> res = await sender.Send(
                    new GetAllDeviceModelsQueryCommand(request.ToPaggination(), request.Term, request.Filtering, request.Sorting));

                return res.ToApiResult();
            })
            .Produces<ListQueryResponse<GetAllDeviceModelsListItem>>();
    }
}
