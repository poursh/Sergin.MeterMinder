using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.SharedKernel.Application.Events;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Events;

/// <summary>
/// Carries a model profile's change to the device profiles on the model, in the save that made it and on the same context,
/// so the whole change is one transaction: a device that inherits a changed encryption or authentication default forgets its
/// push counter; under a standard that derives the title, an unnamed device is named from its device id text when that is a
/// free name of the standard (<see cref="DeviceProfileNameFiller"/>; a set name is never rewritten); and every device is
/// judged again against the model profile as it now is (found tracked, so the new values are used), in one batch with one
/// title lookup, after which a profile elsewhere waiting for a title a device let go of is judged too. None of these steps
/// raises an event, so the dispatcher's next round finds nothing from them. A device profile whose
/// keys this host cannot read is left out (and logged) by the repository, so it cannot fail the model's save.
/// </summary>
/// <remarks>
/// The model's device profiles are loaded tracked, all at once: fine at tens of thousands per model; revisit beyond that.
/// </remarks>
internal sealed class FanOutOnDeviceModelProfileChanged(
    IDeviceModelProfileRepository modelProfiles,
    IDeviceProfileRepository profiles,
    DeviceProfileReassessor reassessor,
    DeviceProfileNameFiller names) : IDomainEventHandler<DeviceModelProfileChanged>
{
    public async Task Handle(DeviceModelProfileChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        // A model profile retired in this same save is no longer the model's: the removal's own handling judges its devices.
        if (await modelProfiles.GetByModelAsync(domainEvent.DeviceModelId, cancellationToken) is not { } model)
        {
            return;
        }

        List<DeviceProfileToJudge> batch =
            [.. (await profiles.GetByModelAsync(domainEvent.DeviceModelId, cancellationToken)).Select(profile => new DeviceProfileToJudge(profile, model))];

        foreach (DeviceProfileToJudge item in batch)
        {
            item.Profile.ForgetPushCounterIfInheriting(domainEvent.EncryptionChanged, domainEvent.AuthenticationChanged);
        }

        await names.FillAsync(batch, listed: null, cancellationToken);
        await reassessor.ReassessAllAsync(batch, cancellationToken);
    }
}
