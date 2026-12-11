using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.GetAll;

public interface IGetAllDeviceModelsQueryRepository
{
    Task<ListQueryResponse<GetAllDeviceModelsListItem>> GetAllAsync(ListQuery query, CancellationToken cancellationToken = default);
}
