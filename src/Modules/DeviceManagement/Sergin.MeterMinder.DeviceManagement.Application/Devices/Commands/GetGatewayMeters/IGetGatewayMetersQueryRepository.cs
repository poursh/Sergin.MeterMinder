using Sergin.MeterMinder.DeviceManagement.Domain.Devices;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.GetGatewayMeters;

public interface IGetGatewayMetersQueryRepository
{
    /// <summary>The gateway's live meters within the caller's reach and the number of the others; null when the gateway is out of reach.</summary>
    Task<GatewayMeterRows?> GetGatewayMetersAsync(DeviceIntenralId gatewayId, CancellationToken cancellationToken = default);
}

public sealed record GatewayMeterRows(IReadOnlyList<GatewayMeterRow> Meters, int InOtherScopes);

/// <summary>One meter as stored, its scope by id: the scope names belong to another module.</summary>
public sealed record GatewayMeterRow(Guid Id, string DeviceId, string DeviceModelName, Guid ScopeId, Guid Version);
