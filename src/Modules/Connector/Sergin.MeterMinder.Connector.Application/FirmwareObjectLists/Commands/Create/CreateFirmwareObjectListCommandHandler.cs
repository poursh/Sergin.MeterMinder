using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Create;

// Creates only the empty manual list: the validator refuses a given device until the device branch exists. A second create
// is refused here, and the primary key (the firmware version's id) is the guarantee when two run at once.
internal sealed class CreateFirmwareObjectListCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository) : ICommandHandler<CreateFirmwareObjectListCommand, CreateFirmwareObjectListCommandResponse>
{
    public async Task<ErrorOr<CreateFirmwareObjectListCommandResponse>> Handle(
        CreateFirmwareObjectListCommand request, CancellationToken cancellationToken)
    {
        if (await repository.ExistsAsync(request.FirmwareVersionId, cancellationToken))
        {
            return FirmwareObjectListErrors.ListExists();
        }

        var list = FirmwareObjectList.CreateEmpty(request.FirmwareVersionId);

        repository.Insert(list);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateFirmwareObjectListCommandResponse(list.Id.Value);
    }
}
