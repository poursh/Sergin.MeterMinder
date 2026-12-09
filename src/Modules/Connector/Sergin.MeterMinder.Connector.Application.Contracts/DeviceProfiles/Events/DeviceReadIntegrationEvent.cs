using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Events;

/// <summary>
/// The Connector read a meter. <c>DeviceId</c> is DeviceManagement's device id, <c>OccurredOnUtc</c> when the read finished,
/// <c>MeterClock</c> the meter's own clock. Never carries a key.
/// </summary>
[IntegrationEventName("cn.device.read.v1")]
public sealed record DeviceReadIntegrationEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    Guid DeviceId,
    string LogicalDeviceName,
    DateTimeOffset MeterClock,
    string SerialNumber,
    long ActiveEnergyImportWh) : IIntegrationEvent;
