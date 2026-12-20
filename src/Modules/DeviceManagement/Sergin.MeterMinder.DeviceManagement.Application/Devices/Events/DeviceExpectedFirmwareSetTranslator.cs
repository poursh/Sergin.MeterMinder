using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Events;

/// <summary>Publishes a device's new expected firmware; the outbox row rides the command's save.</summary>
internal sealed class DeviceExpectedFirmwareSetTranslator : IIntegrationEventTranslator<DeviceExpectedFirmwareSetDomainEvent>
{
    public IIntegrationEvent Translate(DeviceExpectedFirmwareSetDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new DeviceExpectedFirmwareSetIntegrationEvent(
            domainEvent.Id, domainEvent.OccurredOnUtc, domainEvent.DeviceId.Value, domainEvent.ExpectedFirmwareId?.Value);
    }
}
