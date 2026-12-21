using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

internal sealed class GetAllFirmwareVersionsQueryCommandHandler(IGetAllFirmwareVersionsQueryRepository queryRepository)
    : IListQueryHandler<GetAllFirmwareVersionsQueryCommand, GetAllFirmwareVersionsListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetAllFirmwareVersionsListItem>>> Handle(
        GetAllFirmwareVersionsQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetAllFirmwareVersionsListItem> res = await queryRepository.GetAllAsync(request, cancellationToken);

        return res;
    }
}
