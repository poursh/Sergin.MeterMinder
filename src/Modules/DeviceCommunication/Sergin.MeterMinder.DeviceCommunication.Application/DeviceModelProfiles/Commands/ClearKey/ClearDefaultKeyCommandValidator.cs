using FluentValidation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.ClearKey;

// Shape only: a key not held is cleared to no effect, and not-found of the model profile is the handler's.
internal sealed class ClearDefaultKeyCommandValidator : AbstractValidator<ClearDefaultKeyCommand>
{
    public ClearDefaultKeyCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDefaultKeyCommand.Id));

        RuleFor(x => x.Key).IsInEnum();
    }
}
