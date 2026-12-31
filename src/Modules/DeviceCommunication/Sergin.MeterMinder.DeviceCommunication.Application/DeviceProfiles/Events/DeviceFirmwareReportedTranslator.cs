using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>
/// Publishes a changed firmware text as DeviceManagement's own event record (the Connector is the publisher, DM the consumer,
/// and DM references no Connector type); the outbox row rides the save that records the text on the profile.
/// </summary>
internal sealed class DeviceFirmwareReportedTranslator : IIntegrationEventTranslator<DeviceFirmwareReportedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceFirmwareReportedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceFirmwareReportedIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.DeviceId.Value,
            domainEvent.Firmware,
            domainEvent.ReadAtUtc);
    }
}
