using FluentValidation;
using MediatR;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Validations;
using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The rules the three COSEM request validators share, in order, each stopping the rest: the target id is given, the command's
/// own shape, the profile is live and its DeviceManagement device is in the caller's reach (DM's GetOne query, which applies
/// the caller's scope; out of reach reads as a profile that does not exist, and any other DM error is thrown, not
/// refused), the caller holds the command's COSEM right on that same current scope, the profile is Ready, the command's
/// catalog rules, and the profile has no unfinished request (after its stale rows are swept). All advisory: the request
/// table's partial unique index is the guarantee for the last one.
/// <para>
/// The right on the current scope is the server's own guard, not the page's: the pipeline checks the right on the
/// unscoped profile, where a grant on any scope passes, so without it a right held in one scope would act on a device
/// reached through another.
/// </para>
/// <para>
/// A retried run item skips every rule: when a request row for the current run item (<see cref="IRunItemContext"/>)
/// exists, the first attempt passed them, and the handler takes that row over. Judging again could refuse a request the meter
/// is already carrying out.
/// </para>
/// </summary>
internal sealed class CosemRequestCheck(
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    ICosemRequestStore requests,
    CosemLimitsReader limits,
    IScopeAuthorization authorization,
    IRunItemContext runItem,
    ISender sender)
{
    private readonly Dictionary<DeviceProfileId, DeviceProfile?> loaded = [];
    private bool? retry;
    private bool deviceManagementUnavailable;

    /// <summary>
    /// Adds the shared rules to <paramref name="validator"/>, with <paramref name="shape"/> (rules on the command alone) and
    /// <paramref name="catalog"/> (rules that read the profile's catalog) in their places. <paramref name="permission"/> is the
    /// command's own COSEM right, checked again on the current scope.
    /// </summary>
    public void Apply<T>(AbstractValidator<T> validator, PermissionDefinition permission, Action shape, Action catalog)
        where T : IEntityTarget<DeviceProfile, DeviceProfileId>
    {
        ArgumentNullException.ThrowIfNull(validator);
        ArgumentNullException.ThrowIfNull(permission);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(catalog);

        validator.ClassLevelCascadeMode = CascadeMode.Stop;
        validator.WhenAsync(async (_, cancellationToken) => !await IsRetryAsync(cancellationToken), () =>
        {
            validator.RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(IEntityTarget<DeviceProfile, DeviceProfileId>.Id));

            shape();

            validator.RuleFor(x => x.Id).MustExistIn(IsInReachAsync, DeviceProfileTexts.Singular);

            // Set by IsInReachAsync at the start only (no run item): DeviceManagement did not answer, so reach is unknown.
            validator.RuleFor(x => x.Id)
                .Must(_ => !deviceManagementUnavailable)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemDeviceManagementUnavailable));

            // The scope DM's read just reached the device through.
            validator.RuleFor(x => x.Id)
                .MustAsync(async (_, cancellationToken) => await authorization.CurrentUserHasAsync(permission, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NotPermittedOnScope.Detail))
                .OverridePropertyName(CosemErrorCodes.NotPermittedOnScope);

            validator.RuleFor(x => x.Id)
                .MustAsync(IsReadyAsync)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.ProfileNotReady.Detail))
                .OverridePropertyName(CosemErrorCodes.ProfileNotReady);

            catalog();

            validator.RuleFor(x => x.Id)
                .MustAsync(async (id, cancellationToken) =>
                    !await requests.AnyUnfinishedAsync(id, await limits.ReadAsync(id, cancellationToken), cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.RequestInProgress.Detail))
                .OverridePropertyName(CosemErrorCodes.RequestInProgress);
        });
    }

    /// <summary>The entry <paramref name="key"/> names in the catalog of the profile's standard, or null.</summary>
    public async Task<CosemCatalogEntry?> FindEntryAsync(DeviceProfileId id, string key, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await LoadAsync(id, cancellationToken);
        if (profile is null)
        {
            return null;
        }

        DeviceModelProfile? model = profile.DeviceModelId is { } modelId
            ? await modelProfiles.GetByModelAsync(modelId, cancellationToken)
            : null;

        return DeviceStandards.Get(model?.Standard ?? DeviceStandardCode.Generic).Catalog.Find(key);
    }

    private async Task<bool> IsRetryAsync(CancellationToken cancellationToken)
    {
        retry ??= runItem.RunItemId is { } itemId && await requests.FindByRunItemAsync(itemId, cancellationToken) is not null;

        return retry.Value;
    }

    private async Task<bool> IsInReachAsync(DeviceProfileId id, CancellationToken cancellationToken)
    {
        if (await LoadAsync(id, cancellationToken) is not { } profile)
        {
            return false;
        }

        // In process, through the whole pipeline: DM checks its read permission on the caller's current scope and answers
        // NotFound for a device outside the caller's reach. Either refusal hides the profile. Any other error (DM failing
        // for a moment) is not an answer about reach. Inside a run item it is thrown, so the item retries rather than
        // failing for good on a validation error. At the start (a page's circuit, where a throw would end the circuit)
        // it refuses on Id with its own message: try again.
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
            deviceManagementUnavailable = true;
            return true;
        }

        throw new InvalidOperationException(
            $"DeviceManagement could not say whether device {profile.DeviceId.Value} is in reach: {device.FirstError.Code} {device.FirstError.Description}");
    }

    private async Task<bool> IsReadyAsync(DeviceProfileId id, CancellationToken cancellationToken)
        => (await LoadAsync(id, cancellationToken))?.Status == DeviceProfileStatus.Ready;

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
