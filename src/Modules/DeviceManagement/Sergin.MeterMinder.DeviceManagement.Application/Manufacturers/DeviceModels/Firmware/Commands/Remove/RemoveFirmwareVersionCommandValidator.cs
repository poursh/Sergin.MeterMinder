using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Remove;

// Shape only for now. The refusal while a live device expects the version arrives with the device's expected
// firmware column, as RemoveDeviceModelCommandValidator's does with the device's model.
internal sealed class RemoveFirmwareVersionCommandValidator : AbstractValidator<RemoveFirmwareVersionCommand>
{
    public RemoveFirmwareVersionCommandValidator()
    {
        RuleFor(x => x.RootId.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareVersionCommand.RootId));

        RuleFor(x => x.DeviceModelId.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareVersionCommand.DeviceModelId));

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareVersionCommand.Id));
    }
}
