using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetList;

public interface IGetConnectionProfileListQueryRepository
{
    Task<ListQueryResponse<GetConnectionProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default);
}
