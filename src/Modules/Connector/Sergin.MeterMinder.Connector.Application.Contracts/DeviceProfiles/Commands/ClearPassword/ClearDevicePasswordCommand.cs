using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.ClearPassword;

/// <summary>
/// Drops a device's own password, so it inherits its model's default again. Requires <c>permission.cn.devices.keys</c>, and
/// the version the page holds.
/// </summary>
/// <remarks>
/// A transition, hidden in the generated views as <c>ClearDeviceKeyCommand</c> is.
/// </remarks>
public sealed record ClearDevicePasswordCommand(DeviceProfileId Id)
    : ICommand<ClearDevicePasswordCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>;
