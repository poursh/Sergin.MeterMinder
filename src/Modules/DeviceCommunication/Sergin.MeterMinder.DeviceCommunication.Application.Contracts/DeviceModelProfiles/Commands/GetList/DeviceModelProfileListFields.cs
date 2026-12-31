using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;

/// <summary>
/// What the device model profile list may be sorted and filtered by: sorted by the model or its manufacturer, filtered by
/// the standard's stored code (<c>generic</c>, <c>fid2</c> or <c>goldcard-dcu</c>); its search reads the model and the manufacturer.
/// </summary>
public static class DeviceModelProfileListFields
{
    public const string ModelName = "modelName";
    public const string ManufacturerName = "manufacturerName";
    public const string Standard = "standard";

    public static ListFieldSet Set { get; } = ListFieldSet.Create(
        ListField.SortOnly(ModelName),
        ListField.SortOnly(ManufacturerName),
        ListField.FilterOnly(Standard, ListFieldKind.Text, FilteringType.equals));
}
