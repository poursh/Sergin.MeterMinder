using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.Update;

// A mutation of an existing aggregate, so the handler owns not-found. GetAsync hides a deleted device through
// the soft-delete query filter, so updating one is a not-found too.
internal sealed class UpdateDeviceCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IDeviceRepository repository,
    IDateTimeProvider clock) : ICommandHandler<UpdateDeviceCommand, UpdateDeviceCommandResponse>
{
    public async Task<ErrorOr<UpdateDeviceCommandResponse>> Handle(
        UpdateDeviceCommand request, CancellationToken cancellationToken)
    {
        Device? device = await repository.GetAsync(request.Id, cancellationToken);

        if (device is null)
        {
            return Error.NotFound();
        }

        device.Update(request.DeviceId, request.DeviceModelId, clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateDeviceCommandResponse(device.Id.Value);
    }
}
