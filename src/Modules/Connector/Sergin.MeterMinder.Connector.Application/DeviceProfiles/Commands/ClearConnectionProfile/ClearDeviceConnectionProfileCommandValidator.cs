using FluentValidation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.ClearConnectionProfile;

// Shape only: not-found of the profile is the handler's.
internal sealed class ClearDeviceConnectionProfileCommandValidator : AbstractValidator<ClearDeviceConnectionProfileCommand>
{
    public ClearDeviceConnectionProfileCommandValidator() =>
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDeviceConnectionProfileCommand.Id));
}
