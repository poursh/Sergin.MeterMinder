using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetList;

public interface IGetMeterProfileListQueryRepository
{
    Task<ListQueryResponse<GetMeterProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default);
}
