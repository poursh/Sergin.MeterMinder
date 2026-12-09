namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetList;

public sealed record GetDeviceProfileListItem(
    Guid Id,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    string ConnectionProfileName,
    string Status,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet);
