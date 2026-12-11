using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.GetAll;

internal sealed class GetAllDeviceModelsQueryCommandHandler(IGetAllDeviceModelsQueryRepository queryRepository)
    : IListQueryHandler<GetAllDeviceModelsQueryCommand, GetAllDeviceModelsListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>>> Handle(
        GetAllDeviceModelsQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetAllDeviceModelsListItem> res = await queryRepository.GetAllAsync(request, cancellationToken);

        return res;
    }
}
