using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles;

/// <summary>
/// Re-runs <see cref="DeviceProfileReadiness"/> for one profile against its model profile (none: the Generic standard and no
/// defaults), asking the repository whether another live profile holds the title a deriving standard gives it. It stores the
/// result on the profile and raises nothing, so it may run inside a save.
/// </summary>
internal sealed class DeviceProfileReassessor(IDeviceProfileRepository profiles)
{
    public async Task ReassessAsync(DeviceProfile profile, DeviceModelProfile? model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        IDeviceStandard standard = DeviceStandards.Get(model?.Standard ?? DeviceStandardCode.Generic);
        bool heldByOther = false;

        if (standard.DerivesSystemTitle
            && profile.LogicalDeviceName is { } name
            && !standard.ValidateName(name.Value).IsError
            && standard.SystemTitleFor(name, null) is { IsError: false } derived)
        {
            heldByOther = await profiles.IsSystemTitleTakenByOtherAsync(derived.Value, profile.Id, cancellationToken);
        }

        profile.ApplyReadiness(DeviceProfileReadiness.Evaluate(profile, model, standard, heldByOther), standard.DerivesSystemTitle);
    }
}
