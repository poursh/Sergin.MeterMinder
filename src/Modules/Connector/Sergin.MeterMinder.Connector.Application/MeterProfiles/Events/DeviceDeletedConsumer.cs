using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Events;

/// <summary>
/// Retires the meter profile of a device DeviceManagement deleted: <c>Remove</c> is a soft delete, which frees the device
/// id, name and system title for a profile opened later. A device with no live profile changes nothing.
/// </summary>
internal sealed class DeviceDeletedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IMeterProfileRepository profiles)
    : InboxIntegrationEventHandler<DeviceDeletedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceDeletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        MeterProfile? profile = await profiles.GetByDeviceAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken);

        if (profile is not null)
        {
            profiles.Remove(profile);
        }
    }
}
