using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Update;

// CreateConnectionSettingsCommandValidator's rules, with uniqueness excluding the record itself (IsTakenByOtherAsync), so a
// save that keeps the record's own name passes; the message is MustBeUniqueIn's declared text. Not-found is the handler's.
internal sealed class UpdateConnectionSettingsCommandValidator : AbstractValidator<UpdateConnectionSettingsCommand>
{
    public UpdateConnectionSettingsCommandValidator(IConnectionSettingsRepository repository)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateConnectionSettingsCommand.Id));

        RuleFor(x => x.Name.Value)
            .NotEmpty()
            .MaximumLength(ConnectionSettingsName.MaxLength)
            .OverridePropertyName(nameof(UpdateConnectionSettingsCommand.Name));

        RuleFor(x => x.Name)
            .MustAsync(async (command, name, cancellationToken) =>
                !await repository.IsTakenByOtherAsync(name, command.Id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
            .When(x => IsNameShaped(x.Name) && x.Id.Value != Guid.Empty);

        RuleFor(x => x.ClientSystemTitle)
            .Must(title => title.IsEightAscii)
            .WithMessage(_ => ValidationTexts.Template(ConnectionSettingsTexts.ClientSystemTitleFormat));

        RuleFor(x => (int)x.SecurityPolicy.Value)
            .InclusiveBetween(0, SecurityPolicy.Max)
            .OverridePropertyName(nameof(UpdateConnectionSettingsCommand.SecurityPolicy));

        RuleFor(x => x.ResponseTimeout.Value)
            .InclusiveBetween(TimeoutSeconds.Min, TimeoutSeconds.Max)
            .OverridePropertyName(nameof(UpdateConnectionSettingsCommand.ResponseTimeout));

        RuleFor(x => (int)x.MaxPduSize.Value)
            .GreaterThanOrEqualTo(MaxPduSize.Min)
            .OverridePropertyName(nameof(UpdateConnectionSettingsCommand.MaxPduSize));
    }

    private static bool IsNameShaped(ConnectionSettingsName name) =>
        !string.IsNullOrWhiteSpace(name.Value) && name.Value.Length <= ConnectionSettingsName.MaxLength;
}
