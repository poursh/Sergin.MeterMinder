using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Add;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Add;

// The bounds first, then the live firmware copy (advisory). A duplicate is the aggregate's to refuse.
internal sealed class AddFirmwareObjectCommandValidator : AbstractValidator<AddFirmwareObjectCommand>
{
    public AddFirmwareObjectCommandValidator(IDeviceRepository copy)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(AddFirmwareObjectCommand.Id));
        RuleFor(x => x.ClassId).MustBeClassId();
        RuleFor(x => x.Obis).MustBeObis();
        RuleFor(x => x.Version).MustBeObjectVersion();
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty && FirmwareObjectListRules.IsWellFormed(x.ClassId, x.Obis, x.Version));
    }
}
