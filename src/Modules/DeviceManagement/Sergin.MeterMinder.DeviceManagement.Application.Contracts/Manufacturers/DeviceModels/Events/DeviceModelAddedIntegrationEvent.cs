using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;

/// <summary>A device model was added to a manufacturer; carries the manufacturer's name at that moment.</summary>
[IntegrationEventName("dm.device-model.added.v1")]
public sealed record DeviceModelAddedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceModelId, Guid ManufacturerId, string Name, string ManufacturerName)
    : IIntegrationEvent;
