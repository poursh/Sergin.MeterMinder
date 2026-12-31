using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.SetKeys;

// Set keys' rules: a key given is 32 hex digits; blank means "keep", so it passes. The message never repeats the value.
internal sealed class SetDefaultKeysCommandValidator : AbstractValidator<SetDefaultKeysCommand>
{
    public SetDefaultKeysCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetDefaultKeysCommand.Id));

        RuleFor(x => x.EncryptionKeyHex).Must(DeviceKeyHex.IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
        RuleFor(x => x.AuthenticationKeyHex).Must(DeviceKeyHex.IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
        RuleFor(x => x.MasterKeyHex).Must(DeviceKeyHex.IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
    }
}
