using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;

/// <summary>
/// A meter reported the firmware it runs. The Connector publishes this event, so it is a Connector fact; it is declared here
/// because DeviceManagement consumes it and must not reference a Connector type. <paramref name="DeviceId"/> is DM's device id,
/// <paramref name="Firmware"/> the normalized text the meter answered, and <paramref name="ReadAtUtc"/> when it was read.
/// </summary>
[IntegrationEventName("cn.device.firmware-reported.v1")]
public sealed record DeviceFirmwareReportedIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceId, string Firmware, DateTime ReadAtUtc) : IIntegrationEvent;
