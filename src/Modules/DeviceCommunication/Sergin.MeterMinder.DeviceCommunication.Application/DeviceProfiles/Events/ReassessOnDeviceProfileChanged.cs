using Sergin.SharedKernel.Application.Events;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>
/// Re-runs readiness for a device profile that changed, in the save that changed it and on the same context: the profile is
/// found tracked (<c>FindAsync</c> sees one added in this save), and so is its model profile when that is added or changed in
/// the same save. A title the profile let go of frees the profiles waiting for it, judged in the same save too
/// (<see cref="DeviceProfileReassessor.ReleaseAsync"/>). Readiness raises nothing, so the dispatcher's next round finds no further event from it.
/// </summary>
internal sealed class ReassessOnDeviceProfileChanged(
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    DeviceProfileReassessor reassessor) : IDomainEventHandler<DeviceProfileChanged>
{
    public async Task Handle(DeviceProfileChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        if (await profiles.GetAsync(domainEvent.ProfileId, cancellationToken) is not { } profile)
        {
            return;
        }

        DeviceModelProfile? model = profile.DeviceModelId is { } modelId
            ? await modelProfiles.GetByModelAsync(modelId, cancellationToken)
            : null;

        // The change itself may have replaced the title (an entered one), which the judging cannot see: the title stored
        // before this save is let go of too when the profile no longer holds it.
        SystemTitle? stored = profiles.StoredSystemTitleOf(profile);

        await reassessor.ReassessAsync(profile, model, cancellationToken);

        if (stored is not null && stored != profile.SystemTitle)
        {
            await reassessor.ReleaseAsync([stored], cancellationToken);
        }
    }
}
