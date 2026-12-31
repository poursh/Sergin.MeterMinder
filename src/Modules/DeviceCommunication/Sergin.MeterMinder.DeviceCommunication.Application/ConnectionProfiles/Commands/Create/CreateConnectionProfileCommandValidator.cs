using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.Create;

// The client system title's rule names the property itself (the wrapper), so its Error.Code is the property name.
// The unique name is advisory: the partial unique index ix_connection_profile_name is the guarantee.
internal sealed class CreateConnectionProfileCommandValidator : AbstractValidator<CreateConnectionProfileCommand>
{
    public CreateConnectionProfileCommandValidator(IConnectionProfileRepository repository)
    {

        RuleFor(x => x.Name.Value)
            .NotEmpty()
            .MaximumLength(ConnectionProfileName.MaxLength)
            .OverridePropertyName(nameof(CreateConnectionProfileCommand.Name));

        RuleFor(x => x.Name)
            .MustBeUniqueIn(repository)
            .When(x => IsNameShaped(x.Name));

        RuleFor(x => x.ClientSystemTitle)
            .Must(title => title.IsEightAscii)
            .WithMessage(_ => ValidationTexts.Template(ConnectionProfileTexts.ClientSystemTitleFormat));

        RuleFor(x => (int)x.SecurityPolicy.Value)
            .InclusiveBetween(0, SecurityPolicy.Max)
            .OverridePropertyName(nameof(CreateConnectionProfileCommand.SecurityPolicy));

        RuleFor(x => x.ResponseTimeout.Value)
            .InclusiveBetween(TimeoutSeconds.Min, TimeoutSeconds.Max)
            .OverridePropertyName(nameof(CreateConnectionProfileCommand.ResponseTimeout));

        RuleFor(x => (int)x.MaxPduSize.Value)
            .GreaterThanOrEqualTo(MaxPduSize.Min)
            .OverridePropertyName(nameof(CreateConnectionProfileCommand.MaxPduSize));

        RuleFor(x => x.MaxParallelAssociations)
            .InclusiveBetween(MaxParallelAssociations.Min, MaxParallelAssociations.Max);

        RuleFor(x => x.ClockTimeZone)
            .Must(zone => ClockTimeZone.From(zone) is not { } entered || entered is { Value.Length: <= ClockTimeZone.MaxLength, IsKnown: true })
            .WithMessage(_ => ValidationTexts.Template(ConnectionProfileTexts.ClockTimeZoneUnknown));
    }

    private static bool IsNameShaped(ConnectionProfileName name) =>
        !string.IsNullOrWhiteSpace(name.Value) && name.Value.Length <= ConnectionProfileName.MaxLength;
}
