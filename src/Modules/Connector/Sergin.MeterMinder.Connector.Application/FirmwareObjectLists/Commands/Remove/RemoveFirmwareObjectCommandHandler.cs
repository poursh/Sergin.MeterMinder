using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Remove;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Remove;

internal sealed class RemoveFirmwareObjectCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository) : ICommandHandler<RemoveFirmwareObjectCommand, RemoveFirmwareObjectCommandResponse>
{
    public async Task<ErrorOr<RemoveFirmwareObjectCommandResponse>> Handle(
        RemoveFirmwareObjectCommand request, CancellationToken cancellationToken)
    {
        FirmwareObjectList? list = await repository.GetAsync(request.Id, cancellationToken);

        if (list is null)
        {
            return Error.NotFound();
        }

        ErrorOr<CosemObjectRow> row = FirmwareObjectListRules.RowOf(request.ClassId, request.Obis, version: 0);

        if (row.IsError)
        {
            return row.Errors;
        }

        if (!list.Remove(row.Value.ClassId, row.Value.Obis))
        {
            return FirmwareObjectListErrors.ObjectNotInList();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RemoveFirmwareObjectCommandResponse(list.Id.Value);
    }
}
