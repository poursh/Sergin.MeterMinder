using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.SetExpectedFirmware;

// A mutation of an existing aggregate, so the handler owns not-found; GetAsync hides a deleted device and one outside
// the caller's reach.
internal sealed class SetDeviceExpectedFirmwareCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IDeviceRepository repository,
    IDateTimeProvider clock) : ICommandHandler<SetDeviceExpectedFirmwareCommand, SetDeviceExpectedFirmwareCommandResponse>
{
    public async Task<ErrorOr<SetDeviceExpectedFirmwareCommandResponse>> Handle(
        SetDeviceExpectedFirmwareCommand request, CancellationToken cancellationToken)
    {
        Device? device = await repository.GetAsync(request.Id, cancellationToken);

        if (device is null)
        {
            return Error.NotFound();
        }

        device.SetExpectedFirmware(request.FirmwareVersionId, clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetDeviceExpectedFirmwareCommandResponse(device.Id.Value);
    }
}
