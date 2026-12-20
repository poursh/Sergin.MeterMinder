using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;

/// <summary>A firmware version was updated on a device model; carries its version text, trimmed, at that moment.</summary>
[IntegrationEventName("dm.firmware-version.updated.v1")]
public sealed record FirmwareVersionUpdatedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid FirmwareVersionId, Guid DeviceModelId, string Version) : IIntegrationEvent;
