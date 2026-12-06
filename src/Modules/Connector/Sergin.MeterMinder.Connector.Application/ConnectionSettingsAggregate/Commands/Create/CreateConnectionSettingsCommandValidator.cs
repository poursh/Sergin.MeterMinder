using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Create;

// The client system title's rule names the property itself (the wrapper), so its Error.Code is the property name.
// The unique name is advisory: the partial unique index ix_connection_settings_name is the guarantee.
internal sealed class CreateConnectionSettingsCommandValidator : AbstractValidator<CreateConnectionSettingsCommand>
{
    public CreateConnectionSettingsCommandValidator(IConnectionSettingsRepository repository)
    {

        RuleFor(x => x.Name.Value)
            .NotEmpty()
            .MaximumLength(ConnectionSettingsName.MaxLength)
            .OverridePropertyName(nameof(CreateConnectionSettingsCommand.Name));

        RuleFor(x => x.Name)
            .MustBeUniqueIn(repository)
            .When(x => IsNameShaped(x.Name));

        RuleFor(x => x.ClientSystemTitle)
            .Must(title => title.IsEightAscii)
            .WithMessage(_ => ValidationTexts.Template(ConnectionSettingsTexts.ClientSystemTitleFormat));

        RuleFor(x => (int)x.SecurityPolicy.Value)
            .InclusiveBetween(0, SecurityPolicy.Max)
            .OverridePropertyName(nameof(CreateConnectionSettingsCommand.SecurityPolicy));

        RuleFor(x => x.ResponseTimeout.Value)
            .InclusiveBetween(TimeoutSeconds.Min, TimeoutSeconds.Max)
            .OverridePropertyName(nameof(CreateConnectionSettingsCommand.ResponseTimeout));

        RuleFor(x => (int)x.MaxPduSize.Value)
            .GreaterThanOrEqualTo(MaxPduSize.Min)
            .OverridePropertyName(nameof(CreateConnectionSettingsCommand.MaxPduSize));
    }

    private static bool IsNameShaped(ConnectionSettingsName name) =>
        !string.IsNullOrWhiteSpace(name.Value) && name.Value.Length <= ConnectionSettingsName.MaxLength;
}
