using FluentValidation;
using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Validations;
using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;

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
    private bool refused;

    /// <summary>
    /// Set by <see cref="IsInReachAsync"/> at the start only (no run item): DeviceManagement did not answer, so reach is
    /// unknown and the check let the profile through.
    /// </summary>
    public bool DeviceManagementUnavailable { get; private set; }

    /// <summary>
    /// Adds, to <paramref name="validator"/>, the profile being live and its device in the caller's reach, then the caller
    /// holding <paramref name="permission"/> on the current scope (code <see cref="DeviceProfileErrorCodes.NotPermittedOnScope"/>).
    /// The first of these to fail is the only error reported, and the rules given to <see cref="WhenCleared{T}"/> do not run
    /// after it. Call it after the rule on the id being given, and put the validator's other rules in <see cref="WhenCleared{T}"/>.
    /// </summary>
    public void Apply<T>(AbstractValidator<T> validator, PermissionDefinition permission)
        where T : IEntityTarget<DeviceProfile, DeviceProfileId>
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(permission);

        // One validation after another in the same scope: each starts clear.
        validator.RuleFor(x => x.Id)
            .Must(_ =>
            {
                refused = false;
                return true;
            });

        validator.When(x => x.Id.Value != Guid.Empty, () =>
        {
            validator.RuleFor(x => x.Id)
                .MustExistIn(async (id, cancellationToken) => Accept(await IsInReachAsync(id, cancellationToken)), DeviceProfileTexts.Singular);

            validator.RuleFor(x => x.Id)
                .Must(_ => Accept(!DeviceManagementUnavailable))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemDeviceManagementUnavailable))
                .When(_ => !refused);

            validator.RuleFor(x => x.Id)
                .MustAsync(async (_, cancellationToken) => Accept(await HoldsOnCurrentScopeAsync(permission, cancellationToken)))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.ProfileNotPermittedOnScope.Detail))
                .OverridePropertyName(DeviceProfileErrorCodes.NotPermittedOnScope)
                .When(_ => !refused);
        });
    }

    /// <summary>
    /// Adds <paramref name="rules"/> to <paramref name="validator"/> so they run only when the id was given and none of
    /// <see cref="Apply{T}"/>'s rules refused: a refusal is the whole answer, and a field error never shows past it, while
    /// the rules themselves all report.
    /// </summary>
    public void WhenCleared<T>(AbstractValidator<T> validator, Action rules)
        where T : IEntityTarget<DeviceProfile, DeviceProfileId>
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(rules);

        validator.When(x => x.Id.Value != Guid.Empty && !refused, rules);
    }

    /// <summary>The caller holds <paramref name="permission"/> on the current scope, the one DM's read reached the device through.</summary>
    public async Task<bool> HoldsOnCurrentScopeAsync(PermissionDefinition permission, CancellationToken cancellationToken)
        => await authorization.CurrentUserHasAsync(permission, cancellationToken);

    /// <summary>
    /// The DeviceManagement device, for a query that reads the Connector's side of it: refused when the device is out of the caller's
    /// reach, and then when the caller does not hold the read right on the device's scope.
    /// </summary>
    public async Task<ErrorOr<DeviceQueryResponse>> ReadableDeviceAsync(Guid dmDeviceId, CancellationToken cancellationToken)
    {
        ErrorOr<DeviceQueryResponse> device = await CosemDeviceReach.CheckAsync(sender, dmDeviceId, cancellationToken);

        if (!device.IsError && !await HoldsOnCurrentScopeAsync(DeviceProfilePermissions.Read, cancellationToken))
        {
            return Error.Forbidden(
                DeviceProfileErrorCodes.NotPermittedOnScope, DeviceProfileTexts.ProfileNotPermittedOnScope.Detail.Default);
        }

        return device;
    }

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

    private bool Accept(bool passed)
    {
        refused |= !passed;
        return passed;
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
