using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;

/// <summary>
/// One device profile as its pages show it. It carries whether each key is set, never a key: the query reads
/// <c>encryption_key IS NOT NULL</c> and never selects the key columns.
/// </summary>
/// <param name="DeviceIdText">The device's id as DeviceManagement shows it, from the copy of DM's names; DM's internal id
/// when the copy has no row for the device yet.</param>
/// <param name="ModelName">The device's model, from the copy; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="ConnectionProfileId">The connection profile the device names itself; null when it inherits its model's.</param>
/// <param name="Status">Pending or Ready (<c>DeviceProfileStatus</c>'s names).</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null when Ready.</param>
/// <param name="HighestPushCounter">Null until a push is accepted, and again after a key change.</param>
public sealed record DeviceProfileQueryResponse(
    Guid Id,
    Guid DeviceId,
    string DeviceIdText,
    string? ModelName,
    string? ManufacturerName,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    Guid? ConnectionProfileId,
    string? ConnectionProfileName,
    string Status,
    DeviceProfilePendingReason? PendingReason,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet,
    long? HighestPushCounter,
    DateTime? LastReadAtUtc);
