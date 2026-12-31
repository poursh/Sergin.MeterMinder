using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.SetKeys;

// The profile's device is in the caller's reach and the caller holds the keys right on the current scope
// (DeviceProfileScopeCheck). A key given is 32 hex digits; blank means "keep", so it passes. The message never repeats the value.
internal sealed class SetDeviceKeysCommandValidator : AbstractValidator<SetDeviceKeysCommand>
{
    public SetDeviceKeysCommandValidator(DeviceProfileScopeCheck scope)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetDeviceKeysCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Keys);

        scope.WhenCleared(this, () =>
        {
            RuleFor(x => x.EncryptionKeyHex).Must(DeviceKeyHex.IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
            RuleFor(x => x.AuthenticationKeyHex).Must(DeviceKeyHex.IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
            RuleFor(x => x.MasterKeyHex).Must(DeviceKeyHex.IsKeyOrBlank).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.KeyFormat));
        });
    }
}
