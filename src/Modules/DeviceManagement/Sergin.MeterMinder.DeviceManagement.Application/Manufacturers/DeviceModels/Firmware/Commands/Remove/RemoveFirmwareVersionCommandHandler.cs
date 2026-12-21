using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Remove;

internal sealed class RemoveFirmwareVersionCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IManufacturerRepository repository,
    IDateTimeProvider clock) : ICommandHandler<RemoveFirmwareVersionCommand, RemoveFirmwareVersionCommandResponse>
{
    public async Task<ErrorOr<RemoveFirmwareVersionCommandResponse>> Handle(
        RemoveFirmwareVersionCommand request, CancellationToken cancellationToken)
    {
        // GetWithModelsAsync, not GetAsync: RemoveFirmware finds the version in the loaded collection.
        Manufacturer? manufacturer = await repository.GetWithModelsAsync(request.RootId, cancellationToken);

        if (manufacturer is null)
        {
            return Error.NotFound();
        }

        ErrorOr<Deleted> removed = manufacturer.RemoveFirmware(request.DeviceModelId, request.Id, clock.UtcNow);

        if (removed.IsError)
        {
            return removed.Errors;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RemoveFirmwareVersionCommandResponse(request.Id.Value);
    }
}
