using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.RegisterUnderGateway;

// Both lookups hide a deleted device and one outside the caller's reach, so either one missing is the same not-found.
internal sealed class RegisterDeviceUnderGatewayCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IDeviceRepository repository,
    IDateTimeProvider clock) : ICommandHandler<RegisterDeviceUnderGatewayCommand, RegisterDeviceUnderGatewayCommandResponse>
{
    public async Task<ErrorOr<RegisterDeviceUnderGatewayCommandResponse>> Handle(
        RegisterDeviceUnderGatewayCommand request, CancellationToken cancellationToken)
    {
        Device? device = await repository.GetAsync(request.Id, cancellationToken);

        if (device is null || !await repository.ExistsAsync(request.GatewayId, cancellationToken))
        {
            return Error.NotFound();
        }

        device.RegisterUnder(request.GatewayId, clock.UtcNow);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RegisterDeviceUnderGatewayCommandResponse(device.Id.Value);
    }
}
