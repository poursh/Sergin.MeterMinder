using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Create;

// The empty manual list, one with the standard's objects, or a given device's. A second create is refused here, and the primary key (the firmware version's id)
// is the guarantee when two run at once.
internal sealed class CreateFirmwareObjectListCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository,
    PromoteCheck promote,
    StandardObjects standard) : ICommandHandler<CreateFirmwareObjectListCommand, CreateFirmwareObjectListCommandResponse>
{
    public async Task<ErrorOr<CreateFirmwareObjectListCommandResponse>> Handle(
        CreateFirmwareObjectListCommand request, CancellationToken cancellationToken)
    {
        if (await repository.ExistsAsync(request.FirmwareVersionId, cancellationToken))
        {
            return FirmwareObjectListErrors.ListExists();
        }

        ErrorOr<FirmwareObjectList> list = await NewListAsync(request, cancellationToken);

        if (list.IsError)
        {
            return list.Errors;
        }

        repository.Insert(list.Value);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateFirmwareObjectListCommandResponse(list.Value.Id.Value);
    }

    private async Task<ErrorOr<FirmwareObjectList>> NewListAsync(CreateFirmwareObjectListCommand request, CancellationToken cancellationToken)
    {
        if (request.FromStandard)
        {
            IReadOnlyList<CosemObjectRow> objects = await standard.OfAsync(request.FirmwareVersionId, cancellationToken);

            return objects.Count == 0
                ? FirmwareObjectListErrors.StandardListsNothing()
                : FirmwareObjectList.CreateManual(request.FirmwareVersionId, objects);
        }

        if (request.DeviceProfileId is not { } deviceProfileId)
        {
            return FirmwareObjectList.CreateEmpty(request.FirmwareVersionId);
        }

        ErrorOr<PromotableList> device = await promote.ReadAsync(request.FirmwareVersionId, deviceProfileId, cancellationToken);

        return device.Then(taken => FirmwareObjectList.Promote(request.FirmwareVersionId, taken.From, taken.Objects));
    }
}
