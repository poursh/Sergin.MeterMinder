using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Validations;
using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The rules the three COSEM request validators share, in order, each stopping the rest: the target id is given, the command's
/// own shape, the profile is live and its DeviceManagement device is in the caller's reach (<see cref="DeviceProfileScopeCheck"/>:
/// DM's GetOne query, which applies the caller's scope; out of reach reads as a profile that does not exist, and any other
/// DM error is thrown, not refused), the caller holds the command's COSEM right on that same current scope, the profile is Ready, the command's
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
    IDeviceRepository copies,
    DeviceStandardRegistry standards,
    ICosemRequestStore requests,
    CosemLimitsReader limits,
    DeviceProfileScopeCheck scope,
    IRunItemContext runItem)
{
    private readonly Dictionary<DeviceProfileId, DeviceProfile?> loaded = [];
    private bool? retry;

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

            validator.RuleFor(x => x.Id).MustExistIn(scope.IsInReachAsync, DeviceProfileTexts.Singular);

            // Set by the scope check at the start only (no run item): DeviceManagement did not answer, so reach is unknown.
            validator.RuleFor(x => x.Id)
                .Must(_ => !scope.DeviceManagementUnavailable)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemDeviceManagementUnavailable));

            // The scope DM's read just reached the device through.
            validator.RuleFor(x => x.Id)
                .MustAsync(async (_, cancellationToken) => await scope.HoldsOnCurrentScopeAsync(permission, cancellationToken))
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

    /// <summary>The entry <paramref name="key"/> names in the catalog the profile's standard has for the device's kind, or null.</summary>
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

        return (await copies.CatalogForAsync(standards, profile.DeviceModelId, model, cancellationToken)).Find(key);
    }

    /// <summary>True when the profile's device standard reads the attribute by meter and date.</summary>
    public async Task<bool> IsReadByMeterAsync(DeviceProfileId id, ushort classId, string obis, byte index, CancellationToken cancellationToken)
    {
        if (await LoadAsync(id, cancellationToken) is not { } profile || Obis.Parse(obis) is not { IsError: false, Value: var code })
        {
            return false;
        }

        return (await StandardOfAsync(profile, cancellationToken)).Objects.Find(Obis.Format(code), classId)?.Attributes?.Any(a => a.Index == index && a.ByMeter) == true;
    }

    /// <summary>True when what the operation writes there holds a secret, by the profile's device standard: only a ready-made command protects it.</summary>
    public async Task<bool> WritesSecretAsync(DeviceProfileId id, CosemOperation operation, ushort classId, string obis, byte index, CancellationToken cancellationToken)
    {
        if (await LoadAsync(id, cancellationToken) is not { } profile || Obis.Parse(obis) is not { IsError: false, Value: var code })
        {
            return false;
        }

        IDeviceStandard standard = await StandardOfAsync(profile, cancellationToken);
        string logicalName = Obis.Format(code);

        return operation == CosemOperation.Set && CosemShapeSecrets.OfAttribute(standard.Objects, classId, logicalName, index) is not null
            || standard.Catalog.Entries.Any(entry => entry.Operation == operation && entry.ClassId == classId && entry.Obis == logicalName && entry.Index == index
                && entry.Shape is { } shape && CosemShapeSecrets.Has(shape));
    }

    /// <summary>The logical device name of the profile, or null when it has none.</summary>
    public async Task<string?> NameOfAsync(DeviceProfileId id, CancellationToken cancellationToken)
        => (await LoadAsync(id, cancellationToken))?.LogicalDeviceName?.Value;

    private async Task<IDeviceStandard> StandardOfAsync(DeviceProfile profile, CancellationToken cancellationToken)
    {
        DeviceModelProfile? model = profile.DeviceModelId is { } modelId ? await modelProfiles.GetByModelAsync(modelId, cancellationToken) : null;

        return standards.GetOrGeneric(model?.Standard);
    }

    private async Task<bool> IsRetryAsync(CancellationToken cancellationToken)
    {
        retry ??= runItem.RunItemId is { } itemId && await requests.FindByRunItemAsync(itemId, cancellationToken) is not null;

        return retry.Value;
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
