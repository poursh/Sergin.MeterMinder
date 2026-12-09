using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Events;

/// <summary>Publishes a device model renamed under its manufacturer, with both names.</summary>
internal sealed class DeviceModelRenamedTranslator : IIntegrationEventTranslator<DeviceModelRenamedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceModelRenamedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceModelRenamedIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.DeviceModelId.Value,
            domainEvent.ManufacturerId.Value,
            domainEvent.Name.Value,
            domainEvent.ManufacturerName.Value);
    }
}
