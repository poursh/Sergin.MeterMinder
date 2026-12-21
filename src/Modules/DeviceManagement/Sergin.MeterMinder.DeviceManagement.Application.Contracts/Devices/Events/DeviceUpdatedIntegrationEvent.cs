using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;

/// <summary>A device's business id or model changed. Carries both, as they are after the change.</summary>
[IntegrationEventName("dm.device.updated.v1")]
public sealed record DeviceUpdatedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string DeviceIdText, Guid DeviceModelId, Guid? ExpectedFirmwareId = null) : IIntegrationEvent;
