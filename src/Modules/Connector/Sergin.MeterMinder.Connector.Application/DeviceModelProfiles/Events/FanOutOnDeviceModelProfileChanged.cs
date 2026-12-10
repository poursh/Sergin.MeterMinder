using Sergin.MeterMinder.Connector.Application.DeviceProfiles;
using Sergin.SharedKernel.Application.Events;

namespace Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Events;

/// <summary>
/// Carries a model profile's change to the device profiles on the model, in the save that made it and on the same context,
/// so the whole change is one transaction: a device that inherits a changed encryption or authentication default forgets its
/// push counter, and every device is judged again against the model profile as it now is (found tracked, so the new values
/// are used). Neither step raises an event, so the dispatcher's next round finds nothing from them. A device profile whose
/// keys this host cannot read is left out (and logged) by the repository, so it cannot fail the model's save.
/// </summary>
/// <remarks>
/// The model's device profiles are loaded tracked, all at once: fine at tens of thousands per model; revisit beyond that.
/// </remarks>
internal sealed class FanOutOnDeviceModelProfileChanged(
    IDeviceModelProfileRepository modelProfiles,
    IDeviceProfileRepository profiles,
    DeviceProfileReassessor reassessor) : IDomainEventHandler<DeviceModelProfileChanged>
{
    public async Task Handle(DeviceModelProfileChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        // A model profile retired in this same save is no longer the model's: the removal's own handling judges its devices.
        if (await modelProfiles.GetByModelAsync(domainEvent.DeviceModelId, cancellationToken) is not { } model)
        {
            return;
        }

        foreach (DeviceProfile profile in await profiles.GetByModelAsync(domainEvent.DeviceModelId, cancellationToken))
        {
            profile.ForgetPushCounterIfInheriting(domainEvent.EncryptionChanged, domainEvent.AuthenticationChanged);
            await reassessor.ReassessAsync(profile, model, cancellationToken);
        }
    }
}
