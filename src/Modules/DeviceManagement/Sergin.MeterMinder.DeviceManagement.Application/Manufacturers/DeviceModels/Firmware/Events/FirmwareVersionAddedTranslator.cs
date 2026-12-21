using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Events;

/// <summary>Publishes a firmware version added on a device model, with its trimmed text.</summary>
internal sealed class FirmwareVersionAddedTranslator : IIntegrationEventTranslator<FirmwareVersionAddedDomainEvent>
{
    public IIntegrationEvent Translate(FirmwareVersionAddedDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return new FirmwareVersionAddedIntegrationEvent(
            domainEvent.Id,
            domainEvent.OccurredOnUtc,
            domainEvent.FirmwareVersionId.Value,
            domainEvent.DeviceModelId.Value,
            domainEvent.Version.Value);
    }
}
