using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Update;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Update;

// Shape only, like AddFirmwareVersionCommandValidator.
internal sealed class UpdateFirmwareVersionCommandValidator : AbstractValidator<UpdateFirmwareVersionCommand>
{
    public UpdateFirmwareVersionCommandValidator()
    {
        RuleFor(x => x.RootId.Value).NotEmpty().OverridePropertyName(nameof(UpdateFirmwareVersionCommand.RootId));

        RuleFor(x => x.DeviceModelId.Value).NotEmpty().OverridePropertyName(nameof(UpdateFirmwareVersionCommand.DeviceModelId));

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateFirmwareVersionCommand.Id));

        RuleFor(x => x.Version.Value.Trim())
            .NotEmpty()
            .MaximumLength(FirmwareVersionText.MaxLength)
            .OverridePropertyName(nameof(UpdateFirmwareVersionCommand.Version));

        RuleFor(x => x.Note!.Value.Trim())
            .MaximumLength(FirmwareVersionNote.MaxLength)
            .OverridePropertyName(nameof(UpdateFirmwareVersionCommand.Note))
            .When(x => x.Note is not null);
    }
}
