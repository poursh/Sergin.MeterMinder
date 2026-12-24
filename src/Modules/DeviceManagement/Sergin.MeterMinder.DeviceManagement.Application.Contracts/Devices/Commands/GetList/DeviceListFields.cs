using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;

/// <summary>
/// What the device list may be sorted and filtered by — the ids a <c>Sorting</c> or <c>Filtering</c> names. The
/// validator refuses anything else and the query repository maps each to its column.
/// </summary>
public static class DeviceListFields
{
    public const string DeviceId = "deviceId";
    public const string DeviceModelName = "deviceModelName";
    public const string ManufacturerName = "manufacturerName";
    public const string ManufacturerId = "manufacturerId";
    public const string DeviceModelId = "deviceModelId";
    public const string ScopeId = "scopeId";
    public const string CreatedAtUtc = "createdAtUtc";

    /// <summary>The model's kind: sortable, and filterable with equals on the stored name, <c>meter</c> or <c>gateway</c>.</summary>
    public const string Kind = "kind";

    /// <summary>The firmware state by name: sortable, and filterable with equals.</summary>
    public const string FirmwareState = "firmwareState";

    /// <summary>The mismatch filter: <c>equals "true"</c> keeps the devices that are <c>Differs</c> or <c>Unknown</c>.</summary>
    public const string FirmwareMismatch = "firmwareMismatch";

    public static ListFieldSet Set { get; } = ListFieldSet.Create(
        ListField.SortOnly(DeviceId),
        ListField.SortOnly(DeviceModelName),
        ListField.SortOnly(ManufacturerName),
        new ListField(Kind, ListFieldKind.Text, Sortable: true, new HashSet<FilteringType> { FilteringType.equals }),
        new ListField(FirmwareState, ListFieldKind.Text, Sortable: true, new HashSet<FilteringType> { FilteringType.equals }),
        ListField.FilterOnly(FirmwareMismatch, ListFieldKind.Text, FilteringType.equals),
        ListField.FilterOnly(ManufacturerId, ListFieldKind.Identifier, FilteringType.equals),
        ListField.FilterOnly(DeviceModelId, ListFieldKind.Identifier, FilteringType.equals),
        ListField.FilterOnly(ScopeId, ListFieldKind.Identifier, FilteringType.equals),
        ListField.FilterOnly(CreatedAtUtc, ListFieldKind.Instant, FilteringType.between));
}
