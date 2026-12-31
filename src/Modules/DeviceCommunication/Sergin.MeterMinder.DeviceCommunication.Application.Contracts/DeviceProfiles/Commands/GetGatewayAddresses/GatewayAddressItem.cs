namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;

/// <param name="ProfileId">The meter's device profile, which an address is set on.</param>
/// <param name="DeviceId">DeviceManagement's id of the meter.</param>
/// <param name="DeviceIdText">The meter's id as DeviceManagement shows it.</param>
/// <param name="NetworkId">Null while the meter has no address.</param>
/// <param name="PhysicalAddress">Upper-case hex; null while the meter has no address.</param>
/// <param name="Status">Pending or Ready (<c>DeviceProfileStatus</c>'s names).</param>
/// <param name="Version">The profile's row version, to set the address at.</param>
public sealed record GatewayAddressItem(
    Guid ProfileId, Guid DeviceId, string DeviceIdText, byte? NetworkId, string? PhysicalAddress, string Status, Guid Version);
