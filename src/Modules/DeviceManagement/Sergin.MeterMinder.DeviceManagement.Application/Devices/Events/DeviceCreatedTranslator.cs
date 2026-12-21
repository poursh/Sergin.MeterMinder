using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Events;

/// <summary>Publishes a new device to the modules that follow the fleet; the outbox row rides the create's save.</summary>
internal sealed class DeviceCreatedTranslator : IIntegrationEventTranslator<DeviceCreatedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceCreatedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceCreatedIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.DeviceId.Value,
            domainEvent.DeviceIdText.Value,
            domainEvent.DeviceModelId.Value,
            domainEvent.ExpectedFirmwareId?.Value);
    }
}
