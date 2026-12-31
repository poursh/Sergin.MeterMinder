using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Delete;

// The list is not soft deletable: Remove deletes its row and its objects, and the version may be given a list again.
internal sealed class DeleteFirmwareObjectListCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository) : ICommandHandler<DeleteFirmwareObjectListCommand, DeleteFirmwareObjectListCommandResponse>
{
    public async Task<ErrorOr<DeleteFirmwareObjectListCommandResponse>> Handle(
        DeleteFirmwareObjectListCommand request, CancellationToken cancellationToken)
    {
        FirmwareObjectList? list = await repository.GetAsync(request.Id, cancellationToken);

        if (list is null)
        {
            return Error.NotFound();
        }

        repository.Remove(list);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new DeleteFirmwareObjectListCommandResponse(list.Id.Value);
    }
}
