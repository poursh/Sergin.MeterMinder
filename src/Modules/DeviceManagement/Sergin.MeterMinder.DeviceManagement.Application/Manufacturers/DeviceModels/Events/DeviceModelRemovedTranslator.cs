using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Events;

/// <summary>Publishes a device model's removal, on its own or with its manufacturer.</summary>
internal sealed class DeviceModelRemovedTranslator : IIntegrationEventTranslator<DeviceModelRemovedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceModelRemovedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceModelRemovedIntegrationEvent(
            domainEvent.Id, domainEvent.OccurredOnUtc, domainEvent.DeviceModelId.Value, domainEvent.ManufacturerId.Value, domainEvent.Name.Value);
    }
}
