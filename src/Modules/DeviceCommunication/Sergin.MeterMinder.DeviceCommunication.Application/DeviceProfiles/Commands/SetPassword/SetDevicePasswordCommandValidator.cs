using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.SetPassword;

// The profile's device is in the caller's reach and the caller holds the keys right on the current scope
// (DeviceProfileScopeCheck). The message never repeats the password.
internal sealed class SetDevicePasswordCommandValidator : AbstractValidator<SetDevicePasswordCommand>
{
    public SetDevicePasswordCommandValidator(DeviceProfileScopeCheck scope)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetDevicePasswordCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Keys);

        scope.WhenCleared(this, () =>
            RuleFor(x => x.Password).Must(DevicePassword.IsValid).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.PasswordFormat)));
    }
}
