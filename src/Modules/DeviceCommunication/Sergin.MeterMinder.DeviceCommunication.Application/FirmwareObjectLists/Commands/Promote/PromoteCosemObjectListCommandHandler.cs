using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Promote;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Promote;

internal sealed class PromoteCosemObjectListCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IFirmwareObjectListRepository repository,
    PromoteCheck promote) : ICommandHandler<PromoteCosemObjectListCommand, PromoteCosemObjectListCommandResponse>
{
    public async Task<ErrorOr<PromoteCosemObjectListCommandResponse>> Handle(
        PromoteCosemObjectListCommand request, CancellationToken cancellationToken)
    {
        FirmwareObjectList? list = await repository.GetAsync(request.Id, cancellationToken);

        if (list is null)
        {
            return Error.NotFound();
        }

        ErrorOr<PromotableList> device = await promote.ReadAsync(request.Id, request.DeviceProfileId, cancellationToken);

        if (device.IsError)
        {
            return device.Errors;
        }

        list.ReplaceWith(device.Value.From, device.Value.Objects);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new PromoteCosemObjectListCommandResponse(list.Id.Value);
    }
}
