using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.Add;

// Shape only: manufacturer and model existence are the handler's and the aggregate's, version uniqueness is
// Manufacturer.AddFirmware's. The text is judged trimmed, as it is stored.
internal sealed class AddFirmwareVersionCommandValidator : AbstractValidator<AddFirmwareVersionCommand>
{
    public AddFirmwareVersionCommandValidator()
    {
        RuleFor(x => x.RootId.Value).NotEmpty().OverridePropertyName(nameof(AddFirmwareVersionCommand.RootId));

        RuleFor(x => x.DeviceModelId.Value).NotEmpty().OverridePropertyName(nameof(AddFirmwareVersionCommand.DeviceModelId));

        RuleFor(x => x.Version.Value.Trim())
            .NotEmpty()
            .MaximumLength(FirmwareVersionText.MaxLength)
            .OverridePropertyName(nameof(AddFirmwareVersionCommand.Version));

        RuleFor(x => x.Note!.Value.Trim())
            .MaximumLength(FirmwareVersionNote.MaxLength)
            .OverridePropertyName(nameof(AddFirmwareVersionCommand.Note))
            .When(x => x.Note is not null);
    }
}
