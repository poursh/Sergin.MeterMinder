using FluentValidation;
using MediatR;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Validations;
using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles;

/// <summary>
/// Closes the gap an unscoped profile leaves: the pipeline checks a command's permission on the profile, which has no scope,
/// so a grant on any scope passes. The device behind the profile is scoped, in DeviceManagement. This check reaches that
/// device through DM's GetOne query, which applies the caller's current scope (out of reach reads as a profile that does not
/// exist), and then asks for the command's right on that same current scope.
/// </summary>
internal sealed class DeviceProfileScopeCheck(
    IDeviceProfileRepository profiles,
    IScopeAuthorization authorization,
    IRunItemContext runItem,
    ISender sender)
{
    private readonly Dictionary<DeviceProfileId, DeviceProfile?> loaded = [];

    /// <summary>
    /// Set by <see cref="IsInReachAsync"/> at the start only (no run item): DeviceManagement did not answer, so reach is
    /// unknown and the check let the profile through.
    /// </summary>
    public bool DeviceManagementUnavailable { get; private set; }

    /// <summary>
    /// Adds, to <paramref name="validator"/>, the profile being live and its device in the caller's reach, then the caller
    /// holding <paramref name="permission"/> on the current scope (code <see cref="DeviceProfileErrorCodes.NotPermittedOnScope"/>),
    /// each stopping the rest. Call it before the validator's other rules, and after the rule on the id being given.
    /// </summary>
    public void Apply<T>(AbstractValidator<T> validator, PermissionDefinition permission)
        where T : IEntityTarget<DeviceProfile, DeviceProfileId>
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(permission);

        validator.ClassLevelCascadeMode = CascadeMode.Stop;

        validator.RuleFor(x => x.Id).MustExistIn(IsInReachAsync, DeviceProfileTexts.Singular);

        validator.RuleFor(x => x.Id)
            .Must(_ => !DeviceManagementUnavailable)
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemDeviceManagementUnavailable));

        validator.RuleFor(x => x.Id)
            .MustAsync((_, cancellationToken) => HoldsOnCurrentScopeAsync(permission, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.ProfileNotPermittedOnScope.Detail))
            .OverridePropertyName(DeviceProfileErrorCodes.NotPermittedOnScope);
    }

    /// <summary>The caller holds <paramref name="permission"/> on the current scope, the one DM's read reached the device through.</summary>
    public async Task<bool> HoldsOnCurrentScopeAsync(PermissionDefinition permission, CancellationToken cancellationToken)
        => await authorization.CurrentUserHasAsync(permission, cancellationToken);

    /// <summary>
    /// The profile is live and its device is in the caller's reach. In process, through the whole pipeline: DM checks its read
    /// permission on the caller's current scope and answers NotFound for a device outside the caller's reach. Either refusal
    /// hides the profile. Any other error (DM failing for a moment) is not an answer about reach. Inside a run item it is
    /// thrown, so the item retries rather than failing for good on a validation error. At the start (a page's circuit, where
    /// a throw would end the circuit) it sets <see cref="DeviceManagementUnavailable"/> and lets the profile through.
    /// </summary>
    public async Task<bool> IsInReachAsync(DeviceProfileId id, CancellationToken cancellationToken)
    {
        if (await LoadAsync(id, cancellationToken) is not { } profile)
        {
            return false;
        }

        ErrorOr<DeviceQueryResponse> device =
            await sender.Send(new GetDeviceByIdQueryCommand(new DeviceIntenralId(profile.DeviceId.Value)), cancellationToken);

        if (!device.IsError)
        {
            return true;
        }

        if (device.FirstError.Type is ErrorType.NotFound or ErrorType.Forbidden)
        {
            return false;
        }

        if (runItem.RunItemId is null)
        {
            DeviceManagementUnavailable = true;
            return true;
        }

        throw new InvalidOperationException(
            $"DeviceManagement could not say whether device {profile.DeviceId.Value} is in reach: {device.FirstError.Code} {device.FirstError.Description}");
    }

    private async Task<DeviceProfile?> LoadAsync(DeviceProfileId id, CancellationToken cancellationToken)
    {
        if (!loaded.TryGetValue(id, out DeviceProfile? profile))
        {
            profile = await profiles.GetAsync(id, cancellationToken);
            loaded[id] = profile;
        }

        return profile;
    }
}
