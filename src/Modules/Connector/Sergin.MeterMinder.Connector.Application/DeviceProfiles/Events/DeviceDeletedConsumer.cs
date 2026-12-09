using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Events;

/// <summary>
/// Retires the device profile of a device DeviceManagement deleted: <c>Remove</c> is a soft delete, which frees the device
/// id, name and system title for a profile opened later. Either way the device gets a <see cref="RetiredDevice"/> tombstone,
/// so a create that this delete overtook opens nothing when it arrives (<see cref="DeviceCreatedConsumer"/>).
/// </summary>
internal sealed class DeviceDeletedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles)
    : InboxIntegrationEventHandler<DeviceDeletedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceDeletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        DeviceProfile? profile = await profiles.GetByDeviceAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken);

        if (profile is not null)
        {
            profiles.Remove(profile);
        }

        await profiles.MarkRetiredAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken);
    }
}
