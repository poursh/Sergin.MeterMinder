using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.UnregisterFromGateway;

// The gateway is not looked up: a meter can leave one the caller cannot see, or one deleted in a race.
internal sealed class UnregisterDeviceFromGatewayCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IDeviceRepository repository,
    IDateTimeProvider clock) : ICommandHandler<UnregisterDeviceFromGatewayCommand, UnregisterDeviceFromGatewayCommandResponse>
{
    public async Task<ErrorOr<UnregisterDeviceFromGatewayCommandResponse>> Handle(
        UnregisterDeviceFromGatewayCommand request, CancellationToken cancellationToken)
    {
        Device? device = await repository.GetAsync(request.Id, cancellationToken);

        if (device is null)
        {
            return Error.NotFound();
        }

        device.Unregister(clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UnregisterDeviceFromGatewayCommandResponse(device.Id.Value);
    }
}
