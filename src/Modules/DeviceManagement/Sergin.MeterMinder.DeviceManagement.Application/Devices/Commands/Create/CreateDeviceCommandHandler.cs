using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.Create;

internal sealed class CreateDeviceCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IDeviceRepository repository,
    IDateTimeProvider clock) : ICommandHandler<CreateDeviceCommand, CreateDeviceCommandResponse>
{
    public async Task<ErrorOr<CreateDeviceCommandResponse>> Handle(
        CreateDeviceCommand request, CancellationToken cancellationToken)
    {
        var newDevice = Device.Create(request.DeviceId, request.DeviceModelId, clock.UtcNow);

        repository.Insert(newDevice);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateDeviceCommandResponse(newDevice.Id.Value);
    }
}
