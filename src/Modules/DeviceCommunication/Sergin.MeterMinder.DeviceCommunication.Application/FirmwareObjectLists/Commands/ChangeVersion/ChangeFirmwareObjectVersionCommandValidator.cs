using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.ChangeVersion;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.ChangeVersion;

internal sealed class ChangeFirmwareObjectVersionCommandValidator : AbstractValidator<ChangeFirmwareObjectVersionCommand>
{
    public ChangeFirmwareObjectVersionCommandValidator(IDeviceRepository copy)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ChangeFirmwareObjectVersionCommand.Id));
        RuleFor(x => x.ClassId).MustBeClassId();
        RuleFor(x => x.Obis).MustBeObis();
        RuleFor(x => x.Version).MustBeObjectVersion();
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty && FirmwareObjectListRules.IsWellFormed(x.ClassId, x.Obis, x.Version));
    }
}
