using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.SetFirmwareConnection;

// The connection profile chosen must exist, and the firmware version must be a live version of this very model, by the
// copy of DM's versions (advisory, like every repository rule). Not-found of the model profile is the handler's.
internal sealed class SetFirmwareConnectionCommandValidator : AbstractValidator<SetFirmwareConnectionCommand>
{
    public SetFirmwareConnectionCommandValidator(
        IConnectionProfileRepository connectionProfiles, IDeviceModelProfileRepository modelProfiles, IDeviceRepository copy)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetFirmwareConnectionCommand.Id));

        RuleFor(x => x.FirmwareVersionId.Value).NotEmpty().OverridePropertyName(nameof(SetFirmwareConnectionCommand.FirmwareVersionId));

        RuleFor(x => x.ConnectionProfileId.Value).NotEmpty().OverridePropertyName(nameof(SetFirmwareConnectionCommand.ConnectionProfileId));

        RuleFor(x => x.ConnectionProfileId).MustExistIn(connectionProfiles, ConnectionProfileTexts.Singular);

        RuleFor(x => x.FirmwareVersionId)
            .MustAsync(async (command, firmware, cancellationToken) =>
                await modelProfiles.GetAsync(command.Id, cancellationToken) is not { } profile
                || await copy.GetFirmwareAsync(firmware, cancellationToken) is { RemovedAtUtc: null } copied
                    && copied.DeviceModelId == profile.DeviceModelId)
            .WithMessage(_ => ValidationTexts.Template(DeviceModelProfileTexts.FirmwareNotOfModel))
            .When(x => x.Id.Value != Guid.Empty && x.FirmwareVersionId.Value != Guid.Empty);
    }
}
