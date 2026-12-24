namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;

/// <param name="Meters">The meters within the caller's reach from the current scope.</param>
/// <param name="InOtherScopes">How many more live meters the gateway has. A number only: nothing identifies them.</param>
public sealed record GatewayMetersResponse(IReadOnlyList<GatewayMeterItem> Meters, int InOtherScopes);

/// <param name="Id">The meter's internal id.</param>
/// <param name="DeviceId">The meter's device id text.</param>
/// <param name="DeviceModelName">The name of the meter's model.</param>
/// <param name="ScopePath">The names of the meter's scope and of the scopes above it that the caller can work in, outermost first, for display.</param>
/// <param name="Version">The meter's row version, to unregister it with.</param>
public sealed record GatewayMeterItem(Guid Id, string DeviceId, string DeviceModelName, string ScopePath, Guid Version);
