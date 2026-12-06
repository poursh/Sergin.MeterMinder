using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Events;

/// <summary>Publishes a deleted device; the outbox row rides the delete's save.</summary>
internal sealed class DeviceDeletedTranslator : IIntegrationEventTranslator<DeviceDeletedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceDeletedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceDeletedIntegrationEvent(domainEvent.Id, domainEvent.OccurredOnUtc, domainEvent.DeviceId.Value);
    }
}
