namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;

/// <summary>A live firmware version, its model, whether it has an object list, and how many live devices expect it and differ from it.</summary>
/// <param name="FirmwareVersionId">DeviceManagement's id of the version.</param>
/// <param name="Version">The version text, from the copy.</param>
/// <param name="DeviceModelId">DeviceManagement's id of the model the version belongs to.</param>
/// <param name="ModelName">The model's name, from the copy; null while the copy has no row for it.</param>
/// <param name="ManufacturerId">DeviceManagement's id of the model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="HasList">Whether the version has an object list.</param>
/// <param name="DevicesExpecting">The live device profiles expecting the version. Not limited by scope: device profiles are unscoped.</param>
/// <param name="DevicesDiffering">Those whose object list differs from the version's list.</param>
/// <param name="Standard">The code of the device standard the model follows, which can name objects and classes; null while the model has no live profile.</param>
public sealed record FirmwareObjectListHeader(
    Guid FirmwareVersionId,
    string Version,
    Guid DeviceModelId,
    string? ModelName,
    Guid? ManufacturerId,
    bool HasList,
    int DevicesExpecting,
    int DevicesDiffering,
    string? Standard)
{
    /// <summary>How many objects the model's device standard lists: what a new list may start from. 0 when the version has a list.</summary>
    public int StandardObjectCount { get; init; }
}
