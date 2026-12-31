namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetGatewayAddresses;

public interface IGetGatewayAddressesQueryRepository
{
    /// <summary>
    /// The live profiles the Connector holds under the gateway, among <paramref name="deviceIds"/>, in no order. The profiles know
    /// no scope: the caller names the devices the person may see.
    /// </summary>
    Task<IReadOnlyList<GatewayAddressRow>> GetGatewayAddressesAsync(
        Guid gatewayDeviceId, IReadOnlyCollection<Guid> deviceIds, CancellationToken cancellationToken = default);
}

/// <summary>One profile as stored: Postgres has no one-byte number.</summary>
public sealed record GatewayAddressRow(Guid ProfileId, Guid DeviceId, short? NetworkId, string? PhysicalAddress, string Status, Guid Version);
