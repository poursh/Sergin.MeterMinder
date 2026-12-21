using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

public interface IGetAllFirmwareVersionsQueryRepository
{
    Task<ListQueryResponse<GetAllFirmwareVersionsListItem>> GetAllAsync(ListQuery query, CancellationToken cancellationToken = default);
}
