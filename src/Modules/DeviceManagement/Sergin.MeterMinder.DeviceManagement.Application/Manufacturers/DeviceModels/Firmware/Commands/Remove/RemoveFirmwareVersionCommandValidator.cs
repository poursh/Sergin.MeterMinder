using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Remove;

// A soft delete fires no foreign key, so dm.device.expected_firmware_id's RESTRICT does not stop a version a device
// expects from going: this rule does, across every scope. Advisory like every repository rule.
internal sealed class RemoveFirmwareVersionCommandValidator : AbstractValidator<RemoveFirmwareVersionCommand>
{
    public RemoveFirmwareVersionCommandValidator(IManufacturerRepository manufacturers)
    {
        RuleFor(x => x.RootId.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareVersionCommand.RootId));

        RuleFor(x => x.DeviceModelId.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareVersionCommand.DeviceModelId));

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareVersionCommand.Id));

        RuleFor(x => x.Id)
            .MustAsync(async (id, cancellationToken) => !await manufacturers.AnyDeviceExpectingFirmwareAsync(id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(FirmwareVersionTexts.InUse))
            .When(x => x.Id.Value != Guid.Empty);
    }
}
