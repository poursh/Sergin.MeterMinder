using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetList;

internal sealed class GetFirmwareVersionListQueryCommandHandler(IGetFirmwareVersionListQueryRepository repository)
    : IQueryHandler<GetFirmwareVersionListQueryCommand, IReadOnlyList<FirmwareVersionListItem>>
{
    public async Task<ErrorOr<IReadOnlyList<FirmwareVersionListItem>>> Handle(
        GetFirmwareVersionListQueryCommand request, CancellationToken cancellationToken)
    {
        IReadOnlyList<FirmwareVersionListItem> list =
            await repository.GetListAsync(request.RootId, request.DeviceModelId, cancellationToken);

        return list.ToErrorOr();
    }
}
