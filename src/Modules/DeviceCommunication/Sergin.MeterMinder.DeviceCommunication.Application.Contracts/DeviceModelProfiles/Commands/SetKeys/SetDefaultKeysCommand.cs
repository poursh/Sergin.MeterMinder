using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;

/// <summary>
/// Replaces a model's default keys, each 32 hex digits (16 bytes); a key left null or blank keeps the stored one. Requires
/// <c>permission.dc.device-model-profiles.keys</c>, and the version the page holds. The devices on the model that inherit a
/// changed encryption or authentication key forget their push counter in the same save.
/// </summary>
/// <remarks>
/// A transition with its keys <c>NotShown</c>, as <c>SetDeviceKeysCommand</c>: the view hides it and the detail's keys
/// section (<c>SetDefaultKeysDialog</c>) sends it. Its <see cref="ToString"/> prints no key.
/// </remarks>
public sealed record SetDefaultKeysCommand(
    DeviceModelProfileId Id,
    string? EncryptionKeyHex,
    string? AuthenticationKeyHex,
    string? MasterKeyHex)
    : ICommand<SetDefaultKeysCommandResponse>, ITransitionCommand<DeviceModelProfile, DeviceModelProfileId>
{
    public override string ToString() => $"SetDefaultKeysCommand {{ Id = {Id}, keys hidden }}";
}
