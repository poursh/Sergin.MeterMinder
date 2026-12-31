using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists;

/// <summary>
/// The texts only the firmware object list page and the panels that link to it show. The object's field labels (class, OBIS
/// code, version) are <see cref="FirmwareObjectListTexts"/>', whose category these build on.
/// </summary>
public static class FirmwareObjectListUiTexts
{
    private static readonly TextCategory category = FirmwareObjectListTexts.Category;

    public static readonly TextDefinition Title = category.Text("Title", "Firmware object list");

    public static readonly TextDefinition Model = category.Text("Model", "Model");

    public static readonly TextDefinition FirmwareVersion = category.Text("FirmwareVersion", "Firmware version");

    public static readonly TextDefinition Source = category.Text("Source", "Source");

    public static readonly TextDefinition LastChange = category.Text("LastChange", "Last change");

    /// <summary>A list taken from a meter's own: that device's id text, and when its objects were read.</summary>
    public static readonly TextDefinition SourcePromoted = category.Text("SourcePromoted", "Promoted from {Device}, discovered {Time}");

    public static readonly TextDefinition SourceManual = category.Text("SourceManual", "Edited by hand");

    /// <summary>The source as the model table's column names it.</summary>
    public static readonly TextDefinition SourcePromotedShort = category.Text("SourcePromotedShort", "Promoted");

    public static readonly TextDefinition SourceManualShort = category.Text("SourceManualShort", "Manual");

    public static readonly TextDefinition DevicesExpecting = category.Text("DevicesExpecting", "Devices expecting: {Count}");

    public static readonly TextDefinition DevicesDiffering = category.Text("DevicesDiffering", "Differ: {Count}");

    public static readonly TextDefinition NoList = category.Text("NoList", "This firmware version has no object list.");

    public static readonly TextDefinition ObjectsTitle = category.Text("ObjectsTitle", "Objects");

    public static readonly TextDefinition FilterPlaceholder = category.Text("FilterPlaceholder", "Filter by class or OBIS code…");

    public static readonly TextDefinition NoObjects = category.Text("NoObjects", "The list is empty.");

    public static readonly TextDefinition NoMatches = category.Text("NoMatches", "No object matches the filter.");

    public static readonly TextDefinition CreateList = category.Text("CreateList", "Create list");

    public static readonly TextDefinition CreateFromStandard = category.Text("CreateFromStandard", "Create from the standard's list");

    public static readonly TextDefinition AddObject = category.Text("AddObject", "Add object");

    public static readonly TextDefinition ChangeVersion = category.Text("ChangeVersion", "Change version");

    public static readonly TextDefinition Remove = category.Text("Remove", "Remove");

    public static readonly TextDefinition ClearList = category.Text("ClearList", "Clear list");

    public static readonly TextDefinition DeleteList = category.Text("DeleteList", "Delete list");

    public static readonly TextDefinition History = category.Text("History", "History");

    public static readonly TextDefinition Open = category.Text("Open", "Open");

    public static readonly TextDefinition ClearConfirmTitle = category.Text("ClearConfirmTitle", "Clear list");

    public static readonly TextDefinition ClearConfirm = category.Text(
        "ClearConfirm", "Remove all {Count} objects from the list of firmware {Version}? The list stays, empty.");

    public static readonly TextDefinition DeleteConfirmTitle = category.Text("DeleteConfirmTitle", "Delete list");

    public static readonly TextDefinition DeleteConfirm = category.Text(
        "DeleteConfirm", "Delete the object list of firmware {Version}? Its devices then have no firmware list to compare with.");

    public static readonly TextDefinition Created = category.Text("Created", "Object list created.");

    public static readonly TextDefinition ObjectAdded = category.Text("ObjectAdded", "Object added.");

    public static readonly TextDefinition VersionChanged = category.Text("VersionChanged", "Version changed.");

    public static readonly TextDefinition ObjectRemoved = category.Text("ObjectRemoved", "Object removed.");

    public static readonly TextDefinition Cleared = category.Text("Cleared", "List cleared.");

    public static readonly TextDefinition Deleted = category.Text("Deleted", "List deleted.");

    public static readonly TextDefinition AddTitle = category.Text("AddTitle", "Add object");

    public static readonly TextDefinition ChangeVersionTitle = category.Text("ChangeVersionTitle", "Change version of {Obis}");

    public static readonly TextDefinition ChangedMeanwhile = category.Text(
        "ChangedMeanwhile", "The list changed while this dialog was open. What you typed is kept: save again to apply it.");

    /// <summary>The model table's column.</summary>
    public static readonly TextDefinition ObjectListColumn = category.Text("ObjectListColumn", "Object list");

    public static readonly TextDefinition CountAndSource = category.Text("CountAndSource", "Objects: {Count} · {Source}");

    /// <summary>Shown where there is nothing: no list, no model name.</summary>
    public static readonly TextDefinition Dash = category.Text("Dash", "—");
}
