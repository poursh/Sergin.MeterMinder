using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Events;

/// <summary>Publishes a firmware version's removal, on its own or with its device model or manufacturer.</summary>
internal sealed class FirmwareVersionRemovedTranslator : IIntegrationEventTranslator<FirmwareVersionRemovedDomainEvent>
{
    public IIntegrationEvent Translate(FirmwareVersionRemovedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new FirmwareVersionRemovedIntegrationEvent(
            domainEvent.Id, domainEvent.OccurredOnUtc, domainEvent.FirmwareVersionId.Value, domainEvent.DeviceModelId.Value);
    }
}
