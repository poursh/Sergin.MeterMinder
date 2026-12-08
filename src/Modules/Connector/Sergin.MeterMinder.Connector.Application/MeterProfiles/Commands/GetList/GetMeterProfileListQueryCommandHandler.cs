using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetList;

internal sealed class GetMeterProfileListQueryCommandHandler(IGetMeterProfileListQueryRepository queryRepository)
    : IListQueryHandler<GetMeterProfileListQueryCommand, GetMeterProfileListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetMeterProfileListItem>>> Handle(
        GetMeterProfileListQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetMeterProfileListItem> res = await queryRepository.GetListAsync(request, cancellationToken);

        return res;
    }
}
