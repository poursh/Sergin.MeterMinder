using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.SetKeys;

// A key given is 32 hex digits; blank means "keep", so it passes. The message never repeats the value.
internal sealed class SetDeviceKeysCommandValidator : AbstractValidator<SetDeviceKeysCommand>
{
    public SetDeviceKeysCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetDeviceKeysCommand.Id));

        RuleFor(x => x.EncryptionKeyHex).Must(IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
        RuleFor(x => x.AuthenticationKeyHex).Must(IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
        RuleFor(x => x.MasterKeyHex).Must(IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
    }

    private static bool IsKeyOrBlank(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return true;
        }

        string trimmed = hex.Trim();

        return trimmed.Length == DeviceKey.Length * 2 && trimmed.All(char.IsAsciiHexDigit);
    }
}
