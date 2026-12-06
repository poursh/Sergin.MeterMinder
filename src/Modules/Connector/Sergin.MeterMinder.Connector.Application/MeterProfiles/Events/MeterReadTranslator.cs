using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Events;

/// <summary>Publishes a read; the outbox row rides the save that records it on the profile.</summary>
internal sealed class MeterReadTranslator : IIntegrationEventTranslator<MeterReadDomainEvent>
{
    public IIntegrationEvent Translate(MeterReadDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new MeterReadIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.DeviceId.Value,
            domainEvent.LogicalDeviceName.Value,
            domainEvent.Values.MeterClock,
            domainEvent.Values.SerialNumber,
            domainEvent.Values.ActiveEnergyImportWh);
    }
}
