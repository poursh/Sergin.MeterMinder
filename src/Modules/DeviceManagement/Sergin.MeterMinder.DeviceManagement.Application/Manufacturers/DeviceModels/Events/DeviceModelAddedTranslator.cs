using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Events;

/// <summary>Publishes a device model added under its manufacturer, with both names.</summary>
internal sealed class DeviceModelAddedTranslator : IIntegrationEventTranslator<DeviceModelAddedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceModelAddedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceModelAddedIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.DeviceModelId.Value,
            domainEvent.ManufacturerId.Value,
            domainEvent.Name.Value,
            domainEvent.ManufacturerName.Value,
            domainEvent.Kind.ToName());
    }
}
