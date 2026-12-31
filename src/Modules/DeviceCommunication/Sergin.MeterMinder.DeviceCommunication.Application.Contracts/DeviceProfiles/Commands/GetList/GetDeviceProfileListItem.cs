using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;

/// <param name="DeviceIdText">The device's id as DeviceManagement shows it, from the copy of DM's names; DM's internal id
/// when the copy has no row for the device yet.</param>
/// <param name="ModelName">The device's model, from the copy; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="ConnectionProfileName">The effective connection profile's name (own, else its expected firmware's, else the model profile's, else the
/// default record); null when there is none.</param>
/// <param name="ConnectionProfileSource">Where the effective connection profile comes from, as on the detail.</param>
/// <param name="ConnectionProfileFirmwareVersion">The expected firmware's version text when the source is <see cref="ValueSource.FromFirmware"/>; null otherwise.</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null when Ready.</param>
/// <param name="EncryptionKeySource">Where the effective encryption key comes from (own, the model's default, or nowhere).</param>
/// <param name="AuthenticationKeySource">As <paramref name="EncryptionKeySource"/>, for the authentication key.</param>
/// <param name="MasterKeySource">As <paramref name="EncryptionKeySource"/>, for the master key.</param>
/// <param name="ObjectListState">How the objects the meter listed compare with its expected firmware's list.</param>
public sealed record GetDeviceProfileListItem(
    Guid Id,
    string DeviceIdText,
    string? ModelName,
    string? ManufacturerName,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    string? ConnectionProfileName,
    ValueSource ConnectionProfileSource,
    string? ConnectionProfileFirmwareVersion,
    string Status,
    DeviceProfilePendingReason? PendingReason,
    ValueSource EncryptionKeySource,
    ValueSource AuthenticationKeySource,
    ValueSource MasterKeySource,
    ObjectListState ObjectListState);
