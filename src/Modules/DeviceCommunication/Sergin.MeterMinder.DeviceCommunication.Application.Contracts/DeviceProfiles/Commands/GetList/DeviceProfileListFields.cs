using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;

/// <summary>
/// What the device profile list may be sorted and filtered by: sorted by the device's id text, its model or the name,
/// filtered by status (<c>Pending</c> or <c>Ready</c>), by expected firmware and by an object list that differs from its
/// firmware's; its search reads the device's id text, the name, the model and the system title (hex).
/// </summary>
public static class DeviceProfileListFields
{
    public const string DeviceIdText = "deviceIdText";
    public const string ModelName = "modelName";
    public const string LogicalDeviceName = "logicalDeviceName";
    public const string Status = "status";

    /// <summary>The firmware version DeviceManagement expects the device to run.</summary>
    public const string ExpectedFirmwareId = "expectedFirmwareId";

    /// <summary>The object list filter: <c>equals "true"</c> keeps the devices whose state is <c>Differs</c>.</summary>
    public const string ObjectListDiffers = "objectListDiffers";

    public static ListFieldSet Set { get; } = ListFieldSet.Create(
        ListField.SortOnly(DeviceIdText),
        ListField.SortOnly(ModelName),
        ListField.SortOnly(LogicalDeviceName),
        ListField.FilterOnly(Status, ListFieldKind.Text, FilteringType.equals),
        ListField.FilterOnly(ExpectedFirmwareId, ListFieldKind.Identifier, FilteringType.equals),
        ListField.FilterOnly(ObjectListDiffers, ListFieldKind.Text, FilteringType.equals));
}
