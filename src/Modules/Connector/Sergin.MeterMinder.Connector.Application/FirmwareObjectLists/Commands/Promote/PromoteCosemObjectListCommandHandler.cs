using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Promote;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Promote;

internal sealed class PromoteCosemObjectListCommandHandler(
    IConnectorUnitOfWork unitOfWork,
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
