namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetOne;

/// <summary>
/// One meter profile as its pages show it. It carries whether each key is set, never a key: the query reads
/// <c>encryption_key IS NOT NULL</c> and never selects the key columns.
/// </summary>
/// <param name="Status">Pending or Ready (<c>MeterProfileStatus</c>'s names).</param>
/// <param name="HighestPushCounter">Null until a push is accepted, and again after a key change.</param>
public sealed record MeterProfileQueryResponse(
    Guid Id,
    Guid DeviceId,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    Guid ConnectionSettingsId,
    string ConnectionSettingsName,
    string Status,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet,
    long? HighestPushCounter,
    DateTime? LastReadAtUtc);
