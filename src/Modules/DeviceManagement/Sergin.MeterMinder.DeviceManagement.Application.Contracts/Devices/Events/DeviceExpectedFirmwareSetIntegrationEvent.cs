using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;

/// <summary>The firmware version a device is expected to run was set, or with a null id cleared.</summary>
[IntegrationEventName("dm.device.expected-firmware-set.v1")]
public sealed record DeviceExpectedFirmwareSetIntegrationEvent(
    Guid Id, DateTime OccurredOnUtc, Guid DeviceId, Guid? ExpectedFirmwareId) : IIntegrationEvent;
