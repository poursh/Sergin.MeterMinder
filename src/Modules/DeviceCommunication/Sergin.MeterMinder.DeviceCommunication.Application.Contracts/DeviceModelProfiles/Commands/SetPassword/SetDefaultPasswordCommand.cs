using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;

/// <summary>
/// Sets a model's default password, which its devices without one of their own inherit: 1 to 32 printable ASCII characters.
/// Requires <c>permission.dc.device-model-profiles.keys</c>, and the version the page holds.
/// </summary>
/// <remarks>
/// A transition with its password <c>NotShown</c>, as <c>SetDefaultKeysCommand</c>: hidden in the generated views. Its
/// <see cref="ToString"/> prints no password.
/// </remarks>
public sealed record SetDefaultPasswordCommand(DeviceModelProfileId Id, string Password)
    : ICommand<SetDefaultPasswordCommandResponse>, ITransitionCommand<DeviceModelProfile, DeviceModelProfileId>
{
    public override string ToString() => $"SetDefaultPasswordCommand {{ Id = {Id}, password hidden }}";
}
