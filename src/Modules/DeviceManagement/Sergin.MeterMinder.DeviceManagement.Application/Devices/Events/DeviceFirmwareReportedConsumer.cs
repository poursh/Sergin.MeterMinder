using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Events;

/// <summary>
/// Keeps the firmware a meter reported, from the Connector's event: the newest read wins, so a late older report changes
/// nothing. A report for a device that is unknown or deleted is dropped without a throw; the relay would only retry it.
/// </summary>
internal sealed class DeviceFirmwareReportedConsumer(
    IInbox<IDeviceManagementUnitOfWork> inbox,
    IDeviceManagementUnitOfWork unitOfWork,
    IDeviceFirmwareReportRepository reports)
    : InboxIntegrationEventHandler<DeviceFirmwareReportedIntegrationEvent, IDeviceManagementUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceFirmwareReportedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var deviceId = new DeviceIntenralId(integrationEvent.DeviceId);

        if (!await reports.DeviceExistsAsync(deviceId, cancellationToken))
        {
            return;
        }

        DeviceFirmwareReport? stored = await reports.GetAsync(deviceId, cancellationToken);

        if (stored is null)
        {
            reports.Insert(DeviceFirmwareReport.Record(
                deviceId, integrationEvent.Firmware, integrationEvent.ReadAtUtc, integrationEvent.OccurredOnUtc));
        }
        else
        {
            stored.Apply(integrationEvent.Firmware, integrationEvent.ReadAtUtc, integrationEvent.OccurredOnUtc);
        }
    }
}
