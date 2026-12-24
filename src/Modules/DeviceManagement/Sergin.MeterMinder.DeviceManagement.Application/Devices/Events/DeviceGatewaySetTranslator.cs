using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Events;

/// <summary>Publishes a meter's new gateway, or that it has none; the outbox row rides the command's save.</summary>
internal sealed class DeviceGatewaySetTranslator : IIntegrationEventTranslator<DeviceGatewaySetDomainEvent>
{
    public IIntegrationEvent Translate(DeviceGatewaySetDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceGatewaySetIntegrationEvent(
            domainEvent.Id, domainEvent.OccurredOnUtc, domainEvent.DeviceId.Value, domainEvent.GatewayId?.Value);
    }
}
