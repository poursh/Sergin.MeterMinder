using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Add;

// The AddDeviceModel shape: the handler owns not-found for the manufacturer, the aggregate owns not-found for the
// model and the version-uniqueness invariant.
internal sealed class AddFirmwareVersionCommandHandler(
    IDeviceManagementUnitOfWork unitOfWork,
    IManufacturerRepository repository,
    IDateTimeProvider clock) : ICommandHandler<AddFirmwareVersionCommand, AddFirmwareVersionCommandResponse>
{
    public async Task<ErrorOr<AddFirmwareVersionCommandResponse>> Handle(
        AddFirmwareVersionCommand request, CancellationToken cancellationToken)
    {
        // GetWithModelsAsync, not GetAsync: AddFirmware checks the text against the model's loaded versions.
        Manufacturer? manufacturer = await repository.GetWithModelsAsync(request.RootId, cancellationToken);

        if (manufacturer is null)
        {
            return Error.NotFound();
        }

        ErrorOr<FirmwareVersion> added = manufacturer.AddFirmware(
            request.DeviceModelId, request.Version, request.ReleaseDate, request.Note, clock.UtcNow);

        if (added.IsError)
        {
            return added.Errors;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AddFirmwareVersionCommandResponse(added.Value.Id.Value);
    }
}
