using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.Delete;

// A soft delete fires no foreign key, so the RESTRICT on dc.device_profile and dc.device_model_profile does not stop a record
// a live device or model profile uses from going: this rule does. Advisory like every repository rule — a profile opened between this query and
// the save still lands on a deleted record.
internal sealed class DeleteConnectionProfileCommandValidator : AbstractValidator<DeleteConnectionProfileCommand>
{
    public DeleteConnectionProfileCommandValidator(
        IConnectionProfileRepository repository, IDeviceProfileRepository profiles, IDeviceModelProfileRepository modelProfiles)
    {
        // One reason is enough: a record in use is not also reported as the inherited default.
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteConnectionProfileCommand.Id));

        RuleFor(x => x.Id)
            .MustAsync(async (id, cancellationToken) =>
                !await profiles.AnyUsingSettingsAsync(id, cancellationToken)
                && !await modelProfiles.AnyUsingConnectionProfileAsync(id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(ConnectionProfileTexts.InUse))
            .When(x => x.Id.Value != Guid.Empty);

        // The default is also used by every device that names no connection profile through itself or its model; the
        // listener refuses such a device once there is no default, though its status stays Ready.
        RuleFor(x => x.Id)
            .MustAsync(async (id, cancellationToken) =>
                await repository.GetAsync(id, cancellationToken) is not { IsDefault: true }
                || !await profiles.AnyInheritingTheDefaultConnectionProfileAsync(cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(ConnectionProfileTexts.DefaultInherited))
            .When(x => x.Id.Value != Guid.Empty);
    }
}
