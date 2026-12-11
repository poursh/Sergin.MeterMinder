using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetList;

public interface IGetDeviceModelProfileListQueryRepository
{
    Task<ListQueryResponse<GetDeviceModelProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default);
}
