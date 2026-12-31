using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;

/// <param name="ModelName">The model, from the copy of DeviceManagement's names; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="ConnectionProfileName">The connection profile the model names; null when its devices take the default record.</param>
public sealed record GetDeviceModelProfileListItem(
    Guid Id,
    Guid DeviceModelId,
    string? ModelName,
    string? ManufacturerName,
    DeviceStandardCode Standard,
    Guid? ConnectionProfileId,
    string? ConnectionProfileName,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet);
