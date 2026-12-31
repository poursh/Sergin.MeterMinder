namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;

/// <param name="GatewayDeviceId">DeviceManagement's id of the gateway the meter is under; null for a device that connects itself.</param>
/// <param name="ConnectedSinceUtc">When the device's own connection started; null while it has none, and for a meter under a gateway.</param>
/// <param name="GatewayConnected">Whether the meter's gateway is connected; null under no gateway, and when the caller may not see it.</param>
public sealed record DevicePresenceQueryResponse(Guid? GatewayDeviceId, DateTime? ConnectedSinceUtc, bool? GatewayConnected);
