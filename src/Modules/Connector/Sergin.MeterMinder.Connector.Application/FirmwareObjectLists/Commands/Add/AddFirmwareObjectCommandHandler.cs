using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Add;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Add;

internal sealed class AddFirmwareObjectCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository) : ICommandHandler<AddFirmwareObjectCommand, AddFirmwareObjectCommandResponse>
{
    public async Task<ErrorOr<AddFirmwareObjectCommandResponse>> Handle(AddFirmwareObjectCommand request, CancellationToken cancellationToken)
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

        if (!list.Add(row.Value))
        {
            return FirmwareObjectListErrors.ObjectExists();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AddFirmwareObjectCommandResponse(list.Id.Value);
    }
}
