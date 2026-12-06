namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetList;

public sealed record GetMeterProfileListItem(
    Guid Id,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    string ConnectionSettingsName,
    string Status,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet);
