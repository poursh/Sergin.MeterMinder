using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetList;

public sealed record GetMeterProfileListQueryCommand : ListQuery<GetMeterProfileListItem>, IListOf<MeterProfile>
{
    public GetMeterProfileListQueryCommand(
        Paggination paggination,
        Term? term = default,
        Filtering? filtering = default,
        Sorting? sorting = default)
        : base(paggination, term, filtering, sorting)
    {
    }
}
