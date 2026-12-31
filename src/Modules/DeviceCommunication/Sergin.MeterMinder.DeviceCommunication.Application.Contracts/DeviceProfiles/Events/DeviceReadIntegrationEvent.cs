using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Events;

/// <summary>
/// The Connector read a device. <c>DeviceId</c> is DeviceManagement's device id, <c>OccurredOnUtc</c> when the read finished,
/// <c>MeterClock</c> the device's own clock. <c>ActiveEnergyImportWh</c> is null for a gateway, which measures no energy: a
/// consumer must not take that for zero. Never carries a key.
/// </summary>
[IntegrationEventName("dc.device.read.v1")]
public sealed record DeviceReadIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    Guid DeviceId,
    string LogicalDeviceName,
    DateTimeOffset MeterClock,
    string SerialNumber,
    long? ActiveEnergyImportWh) : IIntegrationEvent;
