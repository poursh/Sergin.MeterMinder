using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.GetHeader;

internal sealed class GetFirmwareObjectListHeaderQueryCommandHandler(IFirmwareObjectListQueryRepository repository, StandardObjects standard)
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

        if (header.HasList)
        {
            return header;
        }

        IReadOnlyList<CosemObjectRow> objects = await standard.OfAsync(new FirmwareVersionReference(request.FirmwareVersionId), cancellationToken);

        return header with { StandardObjectCount = objects.Count };
    }
}
