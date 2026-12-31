using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetGatewayAddress;

/// <summary>
/// Records how a meter's gateway addresses it: the network id, and the physical address as 1 to 32 bytes of hex (spaces
/// ignored). Refused for a device under no gateway. Requires <c>permission.dc.devices.update</c>, and the version the page holds.
/// </summary>
/// <remarks>
/// A transition with both values <c>NotShown</c>: the address is asked for in the Connection panel, not in a generated view.
/// </remarks>
public sealed record SetGatewayAddressCommand(DeviceProfileId Id, byte NetworkId, string PhysicalAddressHex)
    : ICommand<SetGatewayAddressCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>;
