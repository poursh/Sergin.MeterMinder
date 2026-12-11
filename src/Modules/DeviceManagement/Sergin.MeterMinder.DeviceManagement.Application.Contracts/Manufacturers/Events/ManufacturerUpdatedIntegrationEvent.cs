using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.Events;

/// <summary>A manufacturer was updated; carries its name after the change.</summary>
[IntegrationEventName("dm.manufacturer.updated.v1")]
public sealed record ManufacturerUpdatedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid ManufacturerId, string Name)
    : IIntegrationEvent;
