using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetList;

internal sealed class GetConnectionProfileListQueryCommandHandler(IGetConnectionProfileListQueryRepository queryRepository)
    : IListQueryHandler<GetConnectionProfileListQueryCommand, GetConnectionProfileListItem>
{
    public async Task<ErrorOr<ListQueryResponse<GetConnectionProfileListItem>>> Handle(
        GetConnectionProfileListQueryCommand request, CancellationToken cancellationToken)
    {
        ListQueryResponse<GetConnectionProfileListItem> res = await queryRepository.GetListAsync(request, cancellationToken);

        return res;
    }
}
