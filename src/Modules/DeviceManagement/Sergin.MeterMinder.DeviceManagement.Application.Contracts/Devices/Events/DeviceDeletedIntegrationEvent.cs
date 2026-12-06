using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;

/// <summary>A device was deleted.</summary>
[IntegrationEventName("dm.device.deleted.v1")]
public sealed record DeviceDeletedIntegrationEvent(Guid Id, DateTime OccurredOnUtc, Guid DeviceId) : IIntegrationEvent;
