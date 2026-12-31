using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetList;

internal sealed class GetDeviceProfileListQueryCommandHandler(IGetDeviceProfileListQueryRepository queryRepository)
    : IListQueryHandler<GetDeviceProfileListQueryCommand, GetDeviceProfileListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetDeviceProfileListItem>>> Handle(
        GetDeviceProfileListQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetDeviceProfileListItem> res = await queryRepository.GetListAsync(request, cancellationToken);

        return res;
    }
}
