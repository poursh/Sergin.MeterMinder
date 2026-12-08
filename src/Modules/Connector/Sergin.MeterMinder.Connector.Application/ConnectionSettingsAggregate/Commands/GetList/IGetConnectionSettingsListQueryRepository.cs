using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetList;

public interface IGetConnectionSettingsListQueryRepository
{
    Task<ListQueryResponse<GetConnectionSettingsListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default);
}
