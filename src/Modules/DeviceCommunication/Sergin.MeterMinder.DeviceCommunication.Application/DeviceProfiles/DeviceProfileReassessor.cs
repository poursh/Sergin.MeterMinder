using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;

/// <summary>
/// Re-runs <see cref="DeviceProfileReadiness"/> for profiles against their model profiles (none: the Generic standard and no
/// defaults) and stores each result on its profile. It raises nothing, so it may run inside a save.
/// <para>
/// Under a deriving standard the rule needs to know whether another live profile holds the derived title: a batch asks the
/// repository once for the holders of every title it derives (<see cref="IDeviceProfileRepository.SystemTitleHoldersAsync"/>,
/// which answers with what this unit of work holds), and keeps that answer current as it settles each profile, so two
/// profiles of one batch never both take a title.
/// </para>
/// <para>
/// A title a profile let go of (its title changed, or it is retired) is <em>released</em>: every live profile Pending
/// <see cref="DeviceProfilePendingReason.SystemTitleInUse"/> whose derived title it is gets judged again in the same save,
/// so it does not wait for a change of its own. Those profiles held no title, so judging them releases nothing further.
/// </para>
/// <para>
/// A gateway whose standard signs in with a password signs in for its meters too, so what a meter needs follows from its
/// gateway's model profile: the live meters of every gateway in a batch are judged with it.
/// Two limits: a meter Ready with no title, since another profile held it, waits for nothing, so it gets the title only at its
/// next change or Sync; and a gateway whose secrets this host cannot read is left out of a model profile's fan-out, so its
/// meters are not judged again by it.
/// </para>
/// </summary>
internal sealed class DeviceProfileReassessor(
    IDeviceProfileRepository profiles, IDeviceModelProfileRepository modelProfiles, DeviceStandardRegistry standards)
{
    /// <summary>Judges one profile, and then the profiles waiting for a title it let go of.</summary>
    public Task ReassessAsync(DeviceProfile profile, DeviceModelProfile? model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return ReassessAllAsync([new DeviceProfileToJudge(profile, model)], cancellationToken);
    }

    /// <summary>
    /// Judges a batch and the meters under its gateways with one title lookup, and then the profiles waiting for a title they
    /// let go of.
    /// </summary>
    public async Task ReassessAllAsync(IReadOnlyCollection<DeviceProfileToJudge> batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);

        await ReassessCompleteAsync(await WithMetersAsync(batch, cancellationToken), cancellationToken);
    }

    /// <summary>
    /// As <see cref="ReassessAllAsync"/>, for a batch that already holds its gateways' meters (Sync's: every stored, readable live
    /// profile; those opened in the run are judged by their own event).
    /// </summary>
    public async Task ReassessCompleteAsync(IReadOnlyCollection<DeviceProfileToJudge> batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);

        IReadOnlySet<SystemTitle> released = await JudgeAsync(batch, cancellationToken);

        await ReleaseAsync(released, cancellationToken);
    }

    /// <summary>Judges again the live profiles Pending <c>SystemTitleInUse</c> whose derived title is one of <paramref name="released"/>.</summary>
    public async Task ReleaseAsync(IReadOnlyCollection<SystemTitle> released, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(released);

        if (released.Count == 0)
        {
            return;
        }

        IReadOnlyCollection<DeviceProfile> waiting = await profiles.GetWaitingForSystemTitleAsync(cancellationToken);

        if (waiting.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile> models = await modelProfiles.GetByModelsAsync(
            [.. waiting.Select(profile => profile.DeviceModelId).OfType<DeviceModelReference>().Distinct()], cancellationToken);

        List<DeviceProfileToJudge> freed = [];

        foreach (DeviceProfile profile in waiting)
        {
            DeviceModelProfile? model = profile.DeviceModelId is { } modelId ? models.GetValueOrDefault(modelId) : null;

            if (DerivedTitle(profile, StandardOf(model)) is { } title && released.Contains(title))
            {
                freed.Add(new DeviceProfileToJudge(profile, model));
            }
        }

        if (freed.Count > 0)
        {
            await JudgeAsync(freed, cancellationToken);
        }
    }

    /// <summary>The batch and the live meters under the devices in it, each once, with their own model profiles.</summary>
    private async Task<IReadOnlyCollection<DeviceProfileToJudge>> WithMetersAsync(
        IReadOnlyCollection<DeviceProfileToJudge> batch, CancellationToken cancellationToken)
    {
        HashSet<DeviceProfileId> included = [.. batch.Select(item => item.Profile.Id)];
        List<DeviceProfile> meters =
        [
            .. (await profiles.GetByGatewaysAsync([.. batch.Select(item => item.Profile.DeviceId).Distinct()], cancellationToken))
                .Where(meter => included.Add(meter.Id)),
        ];

        if (meters.Count == 0)
        {
            return batch;
        }

        IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile> models = await modelProfiles.GetByModelsAsync(
            [.. meters.Select(meter => meter.DeviceModelId).OfType<DeviceModelReference>().Distinct()], cancellationToken);

        return
        [
            .. batch,
            .. meters.Select(meter => new DeviceProfileToJudge(
                meter, meter.DeviceModelId is { } modelId ? models.GetValueOrDefault(modelId) : null)),
        ];
    }

    /// <summary>Those of the batch's gateways that sign in with a password, by the model profiles they are on.</summary>
    private async Task<IReadOnlySet<DeviceReference>> SigningGatewaysAsync(
        IReadOnlyCollection<DeviceProfileToJudge> batch, CancellationToken cancellationToken)
    {
        List<DeviceReference> gateways = [.. batch.Select(item => item.Profile.GatewayDeviceId).OfType<DeviceReference>().Distinct()];

        if (gateways.Count == 0)
        {
            return new HashSet<DeviceReference>();
        }

        IReadOnlyDictionary<DeviceReference, DeviceModelReference> modelOf = await profiles.GetModelsOfAsync(gateways, cancellationToken);
        IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile> models =
            await modelProfiles.GetByModelsAsync([.. modelOf.Values.Distinct()], cancellationToken);

        return new HashSet<DeviceReference>(
            modelOf.Where(entry => StandardOf(models.GetValueOrDefault(entry.Value)).SignIn == DeviceSignIn.Password).Select(entry => entry.Key));
    }

    private async Task<IReadOnlySet<SystemTitle>> JudgeAsync(IReadOnlyCollection<DeviceProfileToJudge> batch, CancellationToken cancellationToken)
    {
        List<(DeviceProfileToJudge Item, IDeviceStandard Standard, SystemTitle? Derived)> judged =
            [.. batch.Select(item => (item, StandardOf(item.Model), DerivedTitle(item.Profile, StandardOf(item.Model))))];

        List<SystemTitle> titles = [.. judged.Select(entry => entry.Derived).OfType<SystemTitle>().Distinct()];
        IReadOnlyCollection<SystemTitleHolder> holders = titles.Count == 0
            ? []
            : await profiles.SystemTitleHoldersAsync(titles, cancellationToken);

        IReadOnlySet<DeviceReference> signingGateways = await SigningGatewaysAsync(batch, cancellationToken);

        Dictionary<SystemTitle, HashSet<DeviceProfileId>> held = [];
        foreach (SystemTitleHolder holder in holders)
        {
            Hold(held, holder.SystemTitle, holder.ProfileId);
        }

        HashSet<SystemTitle> released = [];

        foreach ((DeviceProfileToJudge item, IDeviceStandard standard, SystemTitle? derived) in judged)
        {
            DeviceProfile profile = item.Profile;
            SystemTitle? before = profile.SystemTitle;
            bool heldByOther = derived is not null
                && held.TryGetValue(derived, out HashSet<DeviceProfileId>? ids)
                && ids.Any(id => id != profile.Id);

            bool gatewaySignsIn = profile.GatewayDeviceId is { } gateway && signingGateways.Contains(gateway);

            profile.ApplyReadiness(
                DeviceProfileReadiness.Evaluate(profile, item.Model, standard, heldByOther, gatewaySignsIn), standard.DerivesSystemTitle);

            if (before == profile.SystemTitle)
            {
                continue;
            }

            if (before is not null)
            {
                if (held.TryGetValue(before, out HashSet<DeviceProfileId>? previous))
                {
                    previous.Remove(profile.Id);
                }

                released.Add(before);
            }

            if (profile.SystemTitle is { } now)
            {
                Hold(held, now, profile.Id);
            }
        }

        // A title let go of and taken again in the same batch is not free.
        released.RemoveWhere(title => held.TryGetValue(title, out HashSet<DeviceProfileId>? ids) && ids.Count > 0);

        return released;
    }

    private IDeviceStandard StandardOf(DeviceModelProfile? model) => standards.GetOrGeneric(model?.Standard);

    private static SystemTitle? DerivedTitle(DeviceProfile profile, IDeviceStandard standard)
        => standard.DerivesSystemTitle
            && profile.LogicalDeviceName is { } name
            && !standard.ValidateName(name.Value).IsError
            && standard.SystemTitleFor(name, null) is { IsError: false } derived
                ? derived.Value
                : null;

    private static void Hold(Dictionary<SystemTitle, HashSet<DeviceProfileId>> held, SystemTitle title, DeviceProfileId id)
    {
        if (!held.TryGetValue(title, out HashSet<DeviceProfileId>? ids))
        {
            ids = [];
            held[title] = ids;
        }

        ids.Add(id);
    }
}

/// <summary>A device profile and the profile of the model it is on (none: Generic, no defaults), judged together.</summary>
internal sealed record DeviceProfileToJudge(DeviceProfile Profile, DeviceModelProfile? Model);
