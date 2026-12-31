using FluentValidation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.ClearFirmwareConnection;

// Shape only: a version with no connection profile is cleared to no effect (so a removed version's can still be cleared),
// and not-found of the model profile is the handler's.
internal sealed class ClearFirmwareConnectionCommandValidator : AbstractValidator<ClearFirmwareConnectionCommand>
{
    public ClearFirmwareConnectionCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearFirmwareConnectionCommand.Id));

        RuleFor(x => x.FirmwareVersionId.Value).NotEmpty().OverridePropertyName(nameof(ClearFirmwareConnectionCommand.FirmwareVersionId));
    }
}
