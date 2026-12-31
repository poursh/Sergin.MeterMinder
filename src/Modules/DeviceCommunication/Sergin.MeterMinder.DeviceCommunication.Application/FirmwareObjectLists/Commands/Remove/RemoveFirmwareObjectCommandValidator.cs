using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Remove;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Remove;

internal sealed class RemoveFirmwareObjectCommandValidator : AbstractValidator<RemoveFirmwareObjectCommand>
{
    public RemoveFirmwareObjectCommandValidator(IDeviceRepository copy)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(RemoveFirmwareObjectCommand.Id));
        RuleFor(x => x.ClassId).MustBeClassId();
        RuleFor(x => x.Obis).MustBeObis();
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty && FirmwareObjectListRules.IsWellFormed(x.ClassId, x.Obis));
    }
}
