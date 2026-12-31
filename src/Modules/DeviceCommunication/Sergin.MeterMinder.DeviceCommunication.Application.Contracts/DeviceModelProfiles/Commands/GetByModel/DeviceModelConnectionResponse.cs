using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;

/// <summary>A model profile as the model's page shows it, with how many devices inherit from it and its firmware versions.</summary>
/// <param name="Profile">The model profile.</param>
/// <param name="InheritingDeviceCount">The live device profiles on the model that lack an own key of a kind, or a password, the model has a default for.</param>
/// <param name="Firmwares">One row per live firmware version the Connector has a copy of for the model, ordered by version text, with the connection profile the profile names for it (none: its devices take the model's).</param>
public sealed record DeviceModelConnectionResponse(
    DeviceModelProfileQueryResponse Profile,
    int InheritingDeviceCount,
    IReadOnlyList<FirmwareConnectionItem> Firmwares);

/// <summary>A live firmware version of the model and the connection profile the model profile names for it.</summary>
/// <param name="FirmwareVersionId">DeviceManagement's id of the version.</param>
/// <param name="Version">The version text, from the copy.</param>
/// <param name="ConnectionProfileId">The connection profile named for the version; null when none.</param>
/// <param name="ConnectionProfileName">That connection profile's name, whether or not it is deleted.</param>
/// <param name="ObjectCount">How many objects the version's object list holds; null when the version has no list.</param>
/// <param name="ObjectListSource">Where that list comes from; null when the version has no list.</param>
public sealed record FirmwareConnectionItem(
    Guid FirmwareVersionId,
    string Version,
    Guid? ConnectionProfileId,
    string? ConnectionProfileName,
    int? ObjectCount,
    FirmwareObjectListSource? ObjectListSource);
