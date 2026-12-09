using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.Events;

/// <summary>Publishes a manufacturer's name after an update.</summary>
internal sealed class ManufacturerUpdatedTranslator : IIntegrationEventTranslator<ManufacturerUpdatedDomainEvent>
{
    public IIntegrationEvent Translate(ManufacturerUpdatedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new ManufacturerUpdatedIntegrationEvent(
            domainEvent.Id, domainEvent.OccurredOnUtc, domainEvent.ManufacturerId.Value, domainEvent.Name.Value);
    }
}
