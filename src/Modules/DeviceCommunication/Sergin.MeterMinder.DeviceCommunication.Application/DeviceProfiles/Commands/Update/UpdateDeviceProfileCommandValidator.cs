using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Update;

// Judged by the standard of the device's model profile (Generic when it has none): the name must be valid for it and free
// among the other live profiles; a title given must be 16 hex digits, is refused where the standard derives it from the name
// unless it is the title the profile already holds (the edit form sends the stored title back as it was read), and must be
// free otherwise (both "free" rules advisory: the live-row unique indexes are the guarantee); a connection profile
// chosen must exist. Before those, the profile's device must be in the caller's reach and the caller must hold the update
// right on the current scope (DeviceProfileScopeCheck).
internal sealed class UpdateDeviceProfileCommandValidator : AbstractValidator<UpdateDeviceProfileCommand>
{
    private readonly IDeviceProfileRepository profiles;
    private readonly IDeviceModelProfileRepository modelProfiles;
    private readonly DeviceStandardRegistry standards;

    public UpdateDeviceProfileCommandValidator(
        IDeviceProfileRepository profiles,
        IDeviceModelProfileRepository modelProfiles,
        IConnectionProfileRepository connectionProfiles,
        DeviceProfileScopeCheck scope,
        DeviceStandardRegistry standards)
    {
        this.profiles = profiles;
        this.modelProfiles = modelProfiles;
        this.standards = standards;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateDeviceProfileCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Update);

        scope.WhenCleared(this, () =>
        {
            RuleFor(x => x.LogicalDeviceName)
                .MustAsync(async (command, name, cancellationToken) =>
                    !(await StandardOfAsync(command.Id, cancellationToken)).ValidateName(name!.Value).IsError)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NameInvalidForStandard))
                .When(x => x.LogicalDeviceName is not null && x.Id.Value != Guid.Empty);

            RuleFor(x => x.LogicalDeviceName)
                .MustAsync(async (command, name, cancellationToken) =>
                    !await profiles.IsTakenByOtherAsync(name!, command.Id, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
                .When(x => x.LogicalDeviceName is not null && x.Id.Value != Guid.Empty);

            RuleFor(x => x.SystemTitleHex)
                .Must(IsTitle)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.SystemTitleFormat))
                .When(x => !string.IsNullOrWhiteSpace(x.SystemTitleHex));

            RuleFor(x => x.SystemTitleHex)
                .MustAsync(async (command, hex, cancellationToken) => await IsNotDerivedOrUnchangedAsync(command.Id, hex!, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.SystemTitleDerived))
                .When(x => IsTitle(x.SystemTitleHex) && x.Id.Value != Guid.Empty);

            RuleFor(x => x.SystemTitleHex)
                .MustAsync(async (command, hex, cancellationToken) =>
                    !await profiles.IsSystemTitleTakenByOtherAsync(new SystemTitle(Convert.FromHexString(hex!.Trim())), command.Id, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
                .WhenAsync(async (command, cancellationToken) => IsTitle(command.SystemTitleHex)
                    && command.Id.Value != Guid.Empty
                    && !(await StandardOfAsync(command.Id, cancellationToken)).DerivesSystemTitle);

            RuleFor(x => x.ConnectionProfileId!)
                .MustExistIn(connectionProfiles, ConnectionProfileTexts.Singular)
                .When(x => x.ConnectionProfileId is not null);
        });
    }

    private static bool IsTitle(string? hex)
        => hex is not null && hex.Trim() is { Length: SystemTitle.Length * 2 } trimmed && trimmed.All(char.IsAsciiHexDigit);

    // Under a deriving standard only the title the profile already holds passes: the handler leaves an unchanged title alone.
    private async Task<bool> IsNotDerivedOrUnchangedAsync(DeviceProfileId id, string hex, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await profiles.GetAsync(id, cancellationToken);

        return !(await StandardOfAsync(profile, cancellationToken)).DerivesSystemTitle
            || profile?.SystemTitle == new SystemTitle(Convert.FromHexString(hex.Trim()));
    }

    private async Task<IDeviceStandard> StandardOfAsync(DeviceProfileId id, CancellationToken cancellationToken)
        => await StandardOfAsync(await profiles.GetAsync(id, cancellationToken), cancellationToken);

    private async Task<IDeviceStandard> StandardOfAsync(DeviceProfile? profile, CancellationToken cancellationToken)
    {
        DeviceModelProfile? model = profile?.DeviceModelId is { } modelId ? await modelProfiles.GetByModelAsync(modelId, cancellationToken) : null;

        return standards.GetOrGeneric(model?.Standard);
    }
}
