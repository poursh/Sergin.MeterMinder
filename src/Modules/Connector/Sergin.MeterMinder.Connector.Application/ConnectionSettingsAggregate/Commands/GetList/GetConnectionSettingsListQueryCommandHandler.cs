using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetList;

internal sealed class GetConnectionSettingsListQueryCommandHandler(IGetConnectionSettingsListQueryRepository queryRepository)
    : IListQueryHandler<GetConnectionSettingsListQueryCommand, GetConnectionSettingsListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetConnectionSettingsListItem>>> Handle(
        GetConnectionSettingsListQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetConnectionSettingsListItem> res = await queryRepository.GetListAsync(request, cancellationToken);

        return res;
    }
}
