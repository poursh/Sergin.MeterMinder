using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.GetHeader;

internal sealed class GetFirmwareObjectListHeaderQueryCommandHandler(IFirmwareObjectListQueryRepository repository)
    : IQueryHandler<GetFirmwareObjectListHeaderQueryCommand, FirmwareObjectListHeader>
{
    public async Task<ErrorOr<FirmwareObjectListHeader>> Handle(
        GetFirmwareObjectListHeaderQueryCommand request, CancellationToken cancellationToken)
    {
        FirmwareObjectListHeader? header = await repository.GetHeaderAsync(request.FirmwareVersionId, cancellationToken);

        if (header is null)
        {
            return Error.NotFound();
        }

        return header;
    }
}
