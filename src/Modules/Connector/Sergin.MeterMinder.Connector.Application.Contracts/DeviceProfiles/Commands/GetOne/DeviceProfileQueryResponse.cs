using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;

/// <summary>
/// One device profile as its pages show it. It carries whether each own key is set and where each effective key comes from,
/// never a key: the query reads <c>encryption_key IS NOT NULL</c> and never selects the key columns.
/// </summary>
/// <param name="DeviceIdText">The device's id as DeviceManagement shows it, from the copy of DM's names; DM's internal id
/// when the copy has no row for the device yet.</param>
/// <param name="ModelName">The device's model, from the copy; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="Standard">The model profile's device standard; Generic when the device has no live model profile.</param>
/// <param name="ConnectionProfileId">
/// The connection profile the device names itself; null when it inherits. Kept the device's own, not the effective one, because
/// the edit form fills its picker from it: an effective id there would be saved back as the device's own.
/// </param>
/// <param name="EffectiveConnectionProfileId">The connection profile the device is read with: its own, else its model's, else the default record.</param>
/// <param name="ConnectionProfileName">The effective connection profile's name.</param>
/// <param name="ConnectionProfileSource">Where the effective connection profile comes from.</param>
/// <param name="Status">Pending or Ready (<c>DeviceProfileStatus</c>'s names).</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null when Ready.</param>
/// <param name="EncryptionKeySet">Whether the device holds its own encryption key.</param>
/// <param name="EncryptionKeySource">Where the effective encryption key comes from (own, the model's default, or nowhere).</param>
/// <param name="HighestPushCounter">Null until a push is accepted, and again after the effective key changes.</param>
public sealed record DeviceProfileQueryResponse(
    Guid Id,
    Guid DeviceId,
    string DeviceIdText,
    string? ModelName,
    string? ManufacturerName,
    DeviceStandardCode Standard,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    Guid? ConnectionProfileId,
    Guid? EffectiveConnectionProfileId,
    string? ConnectionProfileName,
    ValueSource ConnectionProfileSource,
    string Status,
    DeviceProfilePendingReason? PendingReason,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet,
    ValueSource EncryptionKeySource,
    ValueSource AuthenticationKeySource,
    ValueSource MasterKeySource,
    long? HighestPushCounter,
    DateTime? LastReadAtUtc);
