using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Clear;

internal sealed class ClearFirmwareObjectListCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository) : ICommandHandler<ClearFirmwareObjectListCommand, ClearFirmwareObjectListCommandResponse>
{
    public async Task<ErrorOr<ClearFirmwareObjectListCommandResponse>> Handle(
        ClearFirmwareObjectListCommand request, CancellationToken cancellationToken)
    {
        FirmwareObjectList? list = await repository.GetAsync(request.Id, cancellationToken);

        if (list is null)
        {
            return Error.NotFound();
        }

        list.Clear();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearFirmwareObjectListCommandResponse(list.Id.Value);
    }
}
