using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.Devices.Events;

/// <summary>
/// Copies a device DeviceManagement changed, when the change is newer than the copy. A device already deleted (its
/// <see cref="RetiredDevice"/> tombstone) takes no late update.
/// </summary>
internal sealed class DeviceUpdatedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<DeviceUpdatedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceUpdatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var device = new DeviceReference(integrationEvent.DeviceId);

        if (await profiles.IsRetiredAsync(device, cancellationToken))
        {
            return;
        }

        new DeviceCopyWriter(copy).WriteDevice(
            await copy.GetDeviceAsync(device, cancellationToken),
            device,
            integrationEvent.DeviceIdText,
            new DeviceModelReference(integrationEvent.DeviceModelId),
            integrationEvent.OccurredOnUtc);
    }
}
