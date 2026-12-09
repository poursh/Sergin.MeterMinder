using Sergin.SharedKernel.Application.Events;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Events;

/// <summary>
/// Re-runs readiness for a device profile that changed, in the save that changed it and on the same context: the profile is
/// found tracked (<c>FindAsync</c> sees one added in this save), and so is its model profile when that is added or changed in
/// the same save. Readiness raises nothing, so the dispatcher's next round finds no further event from it.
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

        await reassessor.ReassessAsync(profile, model, cancellationToken);
    }
}
