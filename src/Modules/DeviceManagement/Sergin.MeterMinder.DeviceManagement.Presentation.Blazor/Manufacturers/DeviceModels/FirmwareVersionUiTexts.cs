using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Manufacturers.DeviceModels;

/// <summary>
/// The texts only the Firmware versions panel of a device model's page shows. The fields, the name and the error texts are
/// in <see cref="FirmwareVersionTexts"/>, whose category these build on.
/// </summary>
public static class FirmwareVersionUiTexts
{
    private static readonly TextCategory category = FirmwareVersionTexts.Category;

    public static readonly TextDefinition Title = category.Text("Title", "Firmware versions");

    /// <summary>The caption after the panel's title that says which module the panel comes from.</summary>
    public static readonly TextDefinition Source = category.Text("Source", "DeviceManagement");

    public static readonly TextDefinition Add = category.Text("Add", "Add firmware version");

    public static readonly TextDefinition EditTitle = category.Text("EditTitle", "Edit firmware version");

    public static readonly TextDefinition DevicesExpecting = category.Text("DevicesExpecting", "Devices expecting it");

    public static readonly TextDefinition ActionsColumn = category.Text("ActionsColumn", "Actions");

    public static readonly TextDefinition Empty = category.Text("Empty", "No firmware versions yet.");

    public static readonly TextDefinition NoReleaseDate = category.Text("NoReleaseDate", "No date");

    public static readonly TextDefinition EditAction = category.Text("EditAction", "Edit {Version}");

    public static readonly TextDefinition RemoveAction = category.Text("RemoveAction", "Remove {Version}");

    public static readonly TextDefinition InUseTooltip =
        category.Text("InUseTooltip", "A device expects this version — change those devices first.");

    public static readonly TextDefinition RemoveNote =
        category.Text("RemoveNote", "Remove is off while a device in any scope expects the version.");

    public static readonly TextDefinition RemoveTitle = category.Text("RemoveTitle", "Remove firmware version");

    public static readonly TextDefinition RemoveConfirm =
        category.Text("RemoveConfirm", "Remove {Version}? Devices can no longer be set to expect it.");

    public static readonly TextDefinition Added = category.Text("Added", "Firmware version added");

    public static readonly TextDefinition Saved = category.Text("Saved", "Firmware version saved");

    public static readonly TextDefinition Removed = category.Text("Removed", "Firmware version removed");

    /// <summary>Shown in a dialog after a stale answer: the typed input is kept and the next save is sent at the current version.</summary>
    public static readonly TextDefinition Changed =
        category.Text("Changed", "The manufacturer changed after this dialog opened. Your input is kept; save again to apply it.");
}
