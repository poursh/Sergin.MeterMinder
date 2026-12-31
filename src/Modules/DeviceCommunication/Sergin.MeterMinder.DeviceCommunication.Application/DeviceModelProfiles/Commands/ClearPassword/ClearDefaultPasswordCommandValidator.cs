using FluentValidation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.ClearPassword;

// Shape only: a password not held is cleared to no effect, and not-found of the model profile is the handler's.
internal sealed class ClearDefaultPasswordCommandValidator : AbstractValidator<ClearDefaultPasswordCommand>
{
    public ClearDefaultPasswordCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDefaultPasswordCommand.Id));
    }
}
