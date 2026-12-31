using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>Publishes a read; the outbox row rides the save that records it on the profile.</summary>
internal sealed class DeviceReadTranslator : IIntegrationEventTranslator<DeviceReadDomainEvent>
{
    public IIntegrationEvent Translate(DeviceReadDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceReadIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.DeviceId.Value,
            domainEvent.LogicalDeviceName.Value,
            domainEvent.Values.MeterClock,
            domainEvent.Values.SerialNumber,
            domainEvent.Values.ActiveEnergyImportWh);
    }
}
