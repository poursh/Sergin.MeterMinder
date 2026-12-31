using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>
/// Records the firmware version DeviceManagement now expects a device to run (null: none), when the event is newer than the
/// last value written. A device with no live profile (not created here yet, or deleted) takes nothing: the profile's own
/// create event carries the value, and Sync catches up one the create overtook.
/// </summary>
internal sealed class DeviceExpectedFirmwareSetConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles)
    : InboxIntegrationEventHandler<DeviceExpectedFirmwareSetIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceExpectedFirmwareSetIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await profiles.GetByDeviceAsync(new DeviceReference(integrationEvent.DeviceId), cancellationToken) is { } profile)
        {
            profile.ApplyExpectedFirmware(
                integrationEvent.ExpectedFirmwareId is { } id ? new FirmwareVersionReference(id) : null,
                integrationEvent.OccurredOnUtc);
        }
    }
}
