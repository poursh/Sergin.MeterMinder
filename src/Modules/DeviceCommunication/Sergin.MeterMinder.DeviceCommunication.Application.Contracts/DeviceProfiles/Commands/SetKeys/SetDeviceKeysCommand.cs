using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetKeys;

/// <summary>
/// Replaces a meter's keys, each 32 hex digits (16 bytes); a key left null or blank keeps the stored one. Requires
/// <c>permission.dc.devices.keys</c>, and the version the page holds.
/// </summary>
/// <remarks>
/// Typed as a transition, not an update: a generated view takes exactly one <c>IUpdateCommand</c> per root, which is
/// <c>UpdateDeviceProfileCommand</c>'s edit form, and the keys are write-only, which no generated form draws. The three keys
/// are <c>NotShown</c> in its configuration, so the type guard sees a transition with nothing but its id; the view hides it
/// and the detail page's Set keys dialog (<c>SetKeysDialog</c>) sends it. Its <see cref="ToString"/> prints no key.
/// </remarks>
public sealed record SetDeviceKeysCommand(
    DeviceProfileId Id,
    string? EncryptionKeyHex,
    string? AuthenticationKeyHex,
    string? MasterKeyHex)
    : ICommand<SetDeviceKeysCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>
{
    public override string ToString() => $"SetDeviceKeysCommand {{ Id = {Id}, keys hidden }}";
}
