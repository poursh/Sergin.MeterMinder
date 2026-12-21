using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.SetExpectedFirmware;

// A version must be a live one of the device's own model. A missing device passes here and is the handler's
// not-found; a cleared version needs no check.
internal sealed class SetDeviceExpectedFirmwareCommandValidator : AbstractValidator<SetDeviceExpectedFirmwareCommand>
{
    public SetDeviceExpectedFirmwareCommandValidator(IDeviceRepository devices, IManufacturerRepository manufacturers)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetDeviceExpectedFirmwareCommand.Id));

        RuleFor(x => x.FirmwareVersionId)
            .MustAsync(async (command, firmwareId, cancellationToken) =>
            {
                Device? device = await devices.GetAsync(command.Id, cancellationToken);

                return device is null
                    || await manufacturers.FirmwareBelongsToModelAsync(firmwareId!, device.DeviceModelId, cancellationToken);
            })
            .WithMessage(_ => ValidationTexts.Template(DeviceTexts.FirmwareOfOtherModel))
            .When(x => x.FirmwareVersionId is not null && x.Id.Value != Guid.Empty);
    }
}
