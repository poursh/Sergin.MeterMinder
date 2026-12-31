using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;

/// <summary>
/// One device model profile as its pages show it. It carries whether each default key and the default password are set,
/// never their values: the query reads <c>encryption_key IS NOT NULL</c> and never selects those columns.
/// </summary>
/// <param name="ModelName">The model, from the copy of DeviceManagement's names; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="ConnectionProfileId">The connection profile the model names; null when its devices take the default record.</param>
/// <param name="DeviceCount">The live device profiles on the model.</param>
/// <param name="ManufacturerId">DeviceManagement's id of the model's manufacturer, from the copy; null while the copy has no row for the model.</param>
/// Last, as the single reads select it after the device count.
public sealed record DeviceModelProfileQueryResponse(
    Guid Id,
    Guid DeviceModelId,
    string? ModelName,
    string? ManufacturerName,
    DeviceStandardCode Standard,
    Guid? ConnectionProfileId,
    string? ConnectionProfileName,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet,
    bool PasswordSet,
    int DeviceCount,
    Guid? ManufacturerId);
