using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Events;

/// <summary>Publishes a device's new id text and model; the outbox row rides the update's save.</summary>
internal sealed class DeviceUpdatedTranslator : IIntegrationEventTranslator<DeviceUpdatedDomainEvent>
{
    public IIntegrationEvent Translate(DeviceUpdatedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceUpdatedIntegrationEvent(
            domainEvent.Id, domainEvent.OccurredOnUtc,
            domainEvent.DeviceId.Value,
            domainEvent.DeviceIdText.Value,
            domainEvent.DeviceModelId.Value,
            domainEvent.ExpectedFirmwareId?.Value);
    }
}
