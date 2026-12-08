using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;

public sealed record GetConnectionSettingsListQueryCommand : ListQuery<GetConnectionSettingsListItem>, IListOf<ConnectionSettings>
{
    public GetConnectionSettingsListQueryCommand(
        Paggination paggination,
        Term? term = default,
        Filtering? filtering = default,
        Sorting? sorting = default)
        : base(paggination, term, filtering, sorting)
    {
    }
}
