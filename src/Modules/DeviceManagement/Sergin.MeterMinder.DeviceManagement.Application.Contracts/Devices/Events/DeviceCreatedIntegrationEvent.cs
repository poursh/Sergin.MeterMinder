using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;

/// <summary>A device was registered. <c>DeviceIdText</c> is its business id (the meter's identifier).</summary>
[IntegrationEventName("dm.device.created.v1")]
public sealed record DeviceCreatedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string DeviceIdText, Guid DeviceModelId, Guid? ExpectedFirmwareId = null) : IIntegrationEvent;
