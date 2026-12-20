using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;

/// <summary>A firmware version was added on a device model; carries its version text, trimmed, at that moment.</summary>
[IntegrationEventName("dm.firmware-version.added.v1")]
public sealed record FirmwareVersionAddedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid FirmwareVersionId, Guid DeviceModelId, string Version) : IIntegrationEvent;
