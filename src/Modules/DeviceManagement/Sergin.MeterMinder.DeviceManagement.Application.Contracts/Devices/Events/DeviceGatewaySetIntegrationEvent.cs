using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;

/// <summary>A meter was registered under a gateway, or with a null id unregistered. Published only on a change.</summary>
[IntegrationEventName("dm.device.gateway-set.v1")]
public sealed record DeviceGatewaySetIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceId, Guid? GatewayId) : IIntegrationEvent;
