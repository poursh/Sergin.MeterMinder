using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.Update;

// The name is FID2 and free among the other live profiles (advisory: ix_meter_profile_logical_device_name is the
// guarantee); the settings record must exist. Not-found of the profile is the handler's.
internal sealed class UpdateMeterProfileCommandValidator : AbstractValidator<UpdateMeterProfileCommand>
{
    public UpdateMeterProfileCommandValidator(IMeterProfileRepository profiles, IConnectionSettingsRepository settings)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateMeterProfileCommand.Id));

        RuleFor(x => x.LogicalDeviceName)
            .Must(name => LogicalDeviceName.IsValid(name!.Value))
            .WithMessage(_ => ValidationTexts.Template(MeterProfileTexts.LogicalDeviceNameFormat))
            .When(x => x.LogicalDeviceName is not null);

        RuleFor(x => x.LogicalDeviceName)
            .MustAsync(async (command, name, cancellationToken) =>
                !await profiles.IsTakenByOtherAsync(name!, command.Id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
            .When(x => x.LogicalDeviceName is not null && LogicalDeviceName.IsValid(x.LogicalDeviceName.Value) && x.Id.Value != Guid.Empty);

        RuleFor(x => x.ConnectionSettingsId)
            .MustExistIn(settings, ConnectionSettingsTexts.Singular);
    }
}
