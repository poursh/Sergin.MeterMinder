using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;

/// <summary>A device model was renamed; carries its new name and the manufacturer's name at that moment.</summary>
[IntegrationEventName("dm.device-model.renamed.v1")]
public sealed record DeviceModelRenamedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceModelId, Guid ManufacturerId, string Name, string ManufacturerName)
    : IIntegrationEvent;
