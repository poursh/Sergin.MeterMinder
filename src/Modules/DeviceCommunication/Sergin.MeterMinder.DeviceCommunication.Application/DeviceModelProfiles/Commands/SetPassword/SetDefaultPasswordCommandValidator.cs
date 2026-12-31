using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.SetPassword;

// The same rule as a device's own password. The message never repeats the password.
internal sealed class SetDefaultPasswordCommandValidator : AbstractValidator<SetDefaultPasswordCommand>
{
    public SetDefaultPasswordCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetDefaultPasswordCommand.Id));

        RuleFor(x => x.Password).Must(DevicePassword.IsValid).WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.PasswordFormat));
    }
}
