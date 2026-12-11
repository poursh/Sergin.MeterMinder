using FluentValidation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.ClearKey;

// Shape only: a key not held is cleared to no effect, and not-found of the profile is the handler's.
internal sealed class ClearDeviceKeyCommandValidator : AbstractValidator<ClearDeviceKeyCommand>
{
    public ClearDeviceKeyCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDeviceKeyCommand.Id));

        RuleFor(x => x.Key).IsInEnum();
    }
}
