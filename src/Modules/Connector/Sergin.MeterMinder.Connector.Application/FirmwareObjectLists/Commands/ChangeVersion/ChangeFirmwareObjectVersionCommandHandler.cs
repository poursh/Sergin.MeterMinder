using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.ChangeVersion;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.ChangeVersion;

internal sealed class ChangeFirmwareObjectVersionCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository)
    : ICommandHandler<ChangeFirmwareObjectVersionCommand, ChangeFirmwareObjectVersionCommandResponse>
{
    public async Task<ErrorOr<ChangeFirmwareObjectVersionCommandResponse>> Handle(
        ChangeFirmwareObjectVersionCommand request, CancellationToken cancellationToken)
    {
        FirmwareObjectList? list = await repository.GetAsync(request.Id, cancellationToken);

        if (list is null)
        {
            return Error.NotFound();
        }

        ErrorOr<CosemObjectRow> row = FirmwareObjectListRules.RowOf(request.ClassId, request.Obis, request.Version);

        if (row.IsError)
        {
            return row.Errors;
        }

        if (!list.ChangeVersion(row.Value.ClassId, row.Value.Obis, row.Value.Version))
        {
            return FirmwareObjectListErrors.ObjectNotInList();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ChangeFirmwareObjectVersionCommandResponse(list.Id.Value);
    }
}
