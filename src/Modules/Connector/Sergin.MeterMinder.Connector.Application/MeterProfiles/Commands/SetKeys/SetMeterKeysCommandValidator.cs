using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.SetKeys;

// A key given is 32 hex digits; blank means "keep", so it passes. The message never repeats the value.
internal sealed class SetMeterKeysCommandValidator : AbstractValidator<SetMeterKeysCommand>
{
    public SetMeterKeysCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetMeterKeysCommand.Id));

        RuleFor(x => x.EncryptionKeyHex).Must(IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(MeterProfileTexts.KeyFormat));
        RuleFor(x => x.AuthenticationKeyHex).Must(IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(MeterProfileTexts.KeyFormat));
        RuleFor(x => x.MasterKeyHex).Must(IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(MeterProfileTexts.KeyFormat));
    }

    private static bool IsKeyOrBlank(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return true;
        }

        string trimmed = hex.Trim();

        return trimmed.Length == MeterKey.Length * 2 && trimmed.All(char.IsAsciiHexDigit);
    }
}
