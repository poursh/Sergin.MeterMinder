using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;

/// <summary>
/// A device model was removed, on its own or with its manufacturer (a manufacturer delete raises one per model). Model ids
/// are never reused, so a consumer may keep the removal for good.
/// </summary>
[IntegrationEventName("dm.device-model.removed.v1")]
public sealed record DeviceModelRemovedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceModelId, Guid ManufacturerId, string Name) : IIntegrationEvent;
