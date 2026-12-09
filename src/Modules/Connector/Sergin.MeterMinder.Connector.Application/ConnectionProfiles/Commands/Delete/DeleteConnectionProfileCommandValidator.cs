using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.Delete;

// A soft delete fires no foreign key, so the RESTRICT on cn.device_profile and cn.device_model_profile does not stop a record
// a live device or model profile uses from going: this rule does. Advisory like every repository rule — a profile opened between this query and
// the save still lands on a deleted record.
internal sealed class DeleteConnectionProfileCommandValidator : AbstractValidator<DeleteConnectionProfileCommand>
{
    public DeleteConnectionProfileCommandValidator(IDeviceProfileRepository profiles, IDeviceModelProfileRepository modelProfiles)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteConnectionProfileCommand.Id));

        RuleFor(x => x.Id)
            .MustAsync(async (id, cancellationToken) =>
                !await profiles.AnyUsingSettingsAsync(id, cancellationToken)
                && !await modelProfiles.AnyUsingConnectionProfileAsync(id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(ConnectionProfileTexts.InUse))
            .When(x => x.Id.Value != Guid.Empty);
    }
}
