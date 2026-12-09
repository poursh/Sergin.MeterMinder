using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetList;

/// <param name="DeviceIdText">The device's id as DeviceManagement shows it, from the copy of DM's names; DM's internal id
/// when the copy has no row for the device yet.</param>
/// <param name="ModelName">The device's model, from the copy; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="ConnectionProfileName">The connection profile the device names itself; null when it inherits its model's.</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null when Ready.</param>
public sealed record GetDeviceProfileListItem(
    Guid Id,
    string DeviceIdText,
    string? ModelName,
    string? ManufacturerName,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    string? ConnectionProfileName,
    string Status,
    DeviceProfilePendingReason? PendingReason,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet);
