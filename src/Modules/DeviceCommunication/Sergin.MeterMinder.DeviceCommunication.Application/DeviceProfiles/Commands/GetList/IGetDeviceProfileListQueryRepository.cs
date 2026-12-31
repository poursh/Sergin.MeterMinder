using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetList;

public interface IGetDeviceProfileListQueryRepository
{
    Task<ListQueryResponse<GetDeviceProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default);
}
