using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>
/// Records the gateway DeviceManagement now has a meter under (null: none), when the event is newer than the last value written.
/// The gateway is not looked up: it may have no profile here yet, or be deleted. A device with no live profile (not created here
/// yet, or deleted) takes nothing, and Sync catches it up.
/// </summary>
internal sealed class DeviceGatewaySetConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles)
    : InboxIntegrationEventHandler<DeviceGatewaySetIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceGatewaySetIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await profiles.GetByDeviceAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken) is { } profile)
        {
            profile.ApplyGateway(
                integrationEvent.GatewayId is { } id ? new DeviceReference(id) : null,
                integrationEvent.OccurredOnUtc);
        }
    }
}
