using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetList;

internal sealed class GetDeviceModelProfileListQueryCommandHandler(IGetDeviceModelProfileListQueryRepository queryRepository)
    : IListQueryHandler<GetDeviceModelProfileListQueryCommand, GetDeviceModelProfileListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetDeviceModelProfileListItem>>> Handle(
        GetDeviceModelProfileListQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetDeviceModelProfileListItem> res = await queryRepository.GetListAsync(request, cancellationToken);

        return res;
    }
}
