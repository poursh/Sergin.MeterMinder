using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearKey;

/// <summary>
/// Drops one of a meter's own keys, so it inherits its model's default again. Requires <c>permission.dc.devices.keys</c>, and
/// the version the page holds.
/// </summary>
/// <remarks>
/// A transition with its key <c>NotShown</c>: the generated views would offer it with nothing to choose the key by, so it is
/// hidden there and sent by the Clear button beside each own key in the Connection panel
/// (<c>DeviceConnectionPanel</c>).
/// </remarks>
public sealed record ClearDeviceKeyCommand(DeviceProfileId Id, DeviceKeyKind Key)
    : ICommand<ClearDeviceKeyCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>;
