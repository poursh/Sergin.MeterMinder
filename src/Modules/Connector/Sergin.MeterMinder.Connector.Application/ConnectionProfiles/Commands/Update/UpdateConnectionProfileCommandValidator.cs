using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.Update;

// CreateConnectionProfileCommandValidator's rules, with uniqueness excluding the record itself (IsTakenByOtherAsync), so a
// save that keeps the record's own name passes; the message is MustBeUniqueIn's declared text. Not-found is the handler's.
internal sealed class UpdateConnectionProfileCommandValidator : AbstractValidator<UpdateConnectionProfileCommand>
{
    public UpdateConnectionProfileCommandValidator(IConnectionProfileRepository repository)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateConnectionProfileCommand.Id));

        RuleFor(x => x.Name.Value)
            .NotEmpty()
            .MaximumLength(ConnectionProfileName.MaxLength)
            .OverridePropertyName(nameof(UpdateConnectionProfileCommand.Name));

        RuleFor(x => x.Name)
            .MustAsync(async (command, name, cancellationToken) =>
                !await repository.IsTakenByOtherAsync(name, command.Id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
            .When(x => IsNameShaped(x.Name) && x.Id.Value != Guid.Empty);

        RuleFor(x => x.ClientSystemTitle)
            .Must(title => title.IsEightAscii)
            .WithMessage(_ => ValidationTexts.Template(ConnectionProfileTexts.ClientSystemTitleFormat));

        RuleFor(x => (int)x.SecurityPolicy.Value)
            .InclusiveBetween(0, SecurityPolicy.Max)
            .OverridePropertyName(nameof(UpdateConnectionProfileCommand.SecurityPolicy));

        RuleFor(x => x.ResponseTimeout.Value)
            .InclusiveBetween(TimeoutSeconds.Min, TimeoutSeconds.Max)
            .OverridePropertyName(nameof(UpdateConnectionProfileCommand.ResponseTimeout));

        RuleFor(x => (int)x.MaxPduSize.Value)
            .GreaterThanOrEqualTo(MaxPduSize.Min)
            .OverridePropertyName(nameof(UpdateConnectionProfileCommand.MaxPduSize));
    }

    private static bool IsNameShaped(ConnectionProfileName name) =>
        !string.IsNullOrWhiteSpace(name.Value) && name.Value.Length <= ConnectionProfileName.MaxLength;
}
