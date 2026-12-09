using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Update;

// The name is FID2 and free among the other live profiles (advisory: ix_device_profile_logical_device_name is the
// guarantee); the settings record must exist. Not-found of the profile is the handler's.
internal sealed class UpdateDeviceProfileCommandValidator : AbstractValidator<UpdateDeviceProfileCommand>
{
    public UpdateDeviceProfileCommandValidator(IDeviceProfileRepository profiles, IConnectionProfileRepository settings)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateDeviceProfileCommand.Id));

        RuleFor(x => x.LogicalDeviceName)
            .Must(name => Fid2Standard.IsFid2Name(name!.Value))
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.LogicalDeviceNameFormat))
            .When(x => x.LogicalDeviceName is not null);

        RuleFor(x => x.LogicalDeviceName)
            .MustAsync(async (command, name, cancellationToken) =>
                !await profiles.IsTakenByOtherAsync(name!, command.Id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
            .When(x => x.LogicalDeviceName is not null && Fid2Standard.IsFid2Name(x.LogicalDeviceName.Value) && x.Id.Value != Guid.Empty);

        RuleFor(x => x.ConnectionProfileId)
            .MustExistIn(settings, ConnectionProfileTexts.Singular);
    }
}
