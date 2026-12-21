using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Create;

// A given device is refused until the device branch of this command exists. The firmware check is advisory.
internal sealed class CreateFirmwareObjectListCommandValidator : AbstractValidator<CreateFirmwareObjectListCommand>
{
    public CreateFirmwareObjectListCommandValidator(IDeviceRepository copy)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.FirmwareVersionId.Value).NotEmpty().OverridePropertyName(nameof(CreateFirmwareObjectListCommand.FirmwareVersionId));

        RuleFor(x => x.DeviceProfileId)
            .Null()
            .WithMessage(_ => ValidationTexts.Template(FirmwareObjectListTexts.FromDeviceUnavailable));

        RuleFor(x => x.FirmwareVersionId).MustBeLiveFirmware(copy).When(x => x.FirmwareVersionId.Value != Guid.Empty);
    }
}
