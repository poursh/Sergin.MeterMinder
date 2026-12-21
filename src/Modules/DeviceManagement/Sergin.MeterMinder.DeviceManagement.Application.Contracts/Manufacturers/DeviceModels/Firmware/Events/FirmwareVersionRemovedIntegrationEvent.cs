using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;

/// <summary>
/// A firmware version was removed, on its own or with its device model or manufacturer (each raises one per version).
/// Version ids are never reused, so a consumer may keep the removal for good.
/// </summary>
[IntegrationEventName("dm.firmware-version.removed.v1")]
public sealed record FirmwareVersionRemovedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid FirmwareVersionId, Guid DeviceModelId) : IIntegrationEvent;
