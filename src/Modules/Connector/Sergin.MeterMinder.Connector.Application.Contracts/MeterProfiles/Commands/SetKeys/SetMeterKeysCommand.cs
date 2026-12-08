using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.SetKeys;

/// <summary>
/// Replaces a meter's keys, each 32 hex digits (16 bytes); a key left null or blank keeps the stored one. Requires
/// <c>permission.cn.meters.keys</c>, and the version the page holds.
/// </summary>
/// <remarks>
/// Typed as a transition, not an update: a generated view takes exactly one <c>IUpdateCommand</c> per root, which is
/// <c>UpdateMeterProfileCommand</c>'s edit form, and the keys are write-only, which no generated form draws. The three keys
/// are <c>NotShown</c> in its configuration, so the type guard sees a transition with nothing but its id; the view hides it
/// and the detail page's Set keys dialog (<c>SetKeysDialog</c>) sends it. Its <see cref="ToString"/> prints no key.
/// </remarks>
public sealed record SetMeterKeysCommand(
    MeterProfileId Id,
    string? EncryptionKeyHex,
    string? AuthenticationKeyHex,
    string? MasterKeyHex)
    : ICommand<SetMeterKeysCommandResponse>, ITransitionCommand<MeterProfile, MeterProfileId>
{
    public override string ToString() => $"SetMeterKeysCommand {{ Id = {Id}, keys hidden }}";
}
