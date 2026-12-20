using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Update;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Update;

internal sealed class UpdateFirmwareVersionCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IManufacturerRepository repository,
    IDateTimeProvider clock) : ICommandHandler<UpdateFirmwareVersionCommand, UpdateFirmwareVersionCommandResponse>
{
    public async Task<ErrorOr<UpdateFirmwareVersionCommandResponse>> Handle(
        UpdateFirmwareVersionCommand request, CancellationToken cancellationToken)
    {
        // GetWithModelsAsync, not GetAsync: UpdateFirmware checks the text against the model's loaded versions.
        Manufacturer? manufacturer = await repository.GetWithModelsAsync(request.RootId, cancellationToken);

        if (manufacturer is null)
        {
            return Error.NotFound();
        }

        ErrorOr<FirmwareVersion> updated = manufacturer.UpdateFirmware(
            request.DeviceModelId, request.Id, request.Version, request.ReleaseDate, request.Note, clock.UtcNow);

        if (updated.IsError)
        {
            return updated.Errors;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateFirmwareVersionCommandResponse(updated.Value.Id.Value);
    }
}
