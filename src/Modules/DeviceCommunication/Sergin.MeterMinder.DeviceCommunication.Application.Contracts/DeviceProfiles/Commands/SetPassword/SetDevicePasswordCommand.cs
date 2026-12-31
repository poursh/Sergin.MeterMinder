using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;

/// <summary>
/// Sets a device's own password, which wins over its model's: 1 to 32 printable ASCII characters. Requires
/// <c>permission.dc.devices.keys</c>, and the version the page holds.
/// </summary>
/// <remarks>
/// A transition with its password <c>NotShown</c>, as <c>SetDeviceKeysCommand</c>: hidden in the generated views. Its
/// <see cref="ToString"/> prints no password.
/// </remarks>
public sealed record SetDevicePasswordCommand(DeviceProfileId Id, string Password)
    : ICommand<SetDevicePasswordCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>
{
    public override string ToString() => $"SetDevicePasswordCommand {{ Id = {Id}, password hidden }}";
}
