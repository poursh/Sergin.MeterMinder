using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>
/// Retires the device profile of a device DeviceManagement deleted: <c>Remove</c> is a soft delete, which frees the device
/// id, name and system title for a profile opened later. Either way the device gets a <see cref="RetiredDevice"/> tombstone,
/// so a create or update that this delete overtook opens and copies nothing when it arrives (<see cref="DeviceCreatedConsumer"/>).
/// The device's row in the copy of DM's names goes too, and a profile Pending <c>SystemTitleInUse</c> for the retired
/// profile's title is judged again in the same save.
/// </summary>
internal sealed class DeviceDeletedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IDeviceRepository copy,
    DeviceProfileReassessor reassessor)
    : InboxIntegrationEventHandler<DeviceDeletedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceDeletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        DeviceProfile? profile = await profiles.GetByDeviceAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken);

        if (profile is not null)
        {
            SystemTitle? held = profiles.StoredSystemTitleOf(profile) ?? profile.SystemTitle;
            profile.ReleaseSystemTitle();
            profiles.Remove(profile);

            // Its title is free now: a profile waiting for it is judged again in this save.
            if (held is not null)
            {
                await reassessor.ReleaseAsync([held], cancellationToken);
            }
        }

        Device? copied = await copy.GetDeviceAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken);

        if (copied is not null)
        {
            copy.Remove(copied);
        }

        await profiles.MarkRetiredAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken);
    }
}
