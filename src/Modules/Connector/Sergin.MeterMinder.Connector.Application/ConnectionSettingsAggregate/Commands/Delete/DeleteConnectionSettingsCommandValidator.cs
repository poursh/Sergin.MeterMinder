using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Delete;

// A soft delete fires no foreign key, so cn.meter_profile.connection_settings_id's RESTRICT does not stop a record a live
// profile uses from going: this rule does. Advisory like every repository rule — a profile opened between this query and
// the save still lands on a deleted record.
internal sealed class DeleteConnectionSettingsCommandValidator : AbstractValidator<DeleteConnectionSettingsCommand>
{
    public DeleteConnectionSettingsCommandValidator(IMeterProfileRepository profiles)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteConnectionSettingsCommand.Id));

        RuleFor(x => x.Id)
            .MustAsync(async (id, cancellationToken) => !await profiles.AnyUsingSettingsAsync(id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(ConnectionSettingsTexts.InUse))
            .When(x => x.Id.Value != Guid.Empty);
    }
}
