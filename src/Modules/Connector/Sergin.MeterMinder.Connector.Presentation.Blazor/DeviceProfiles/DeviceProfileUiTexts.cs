using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles;

/// <summary>
/// The texts only the device profile pages show. The fields, the name, the statuses and the error texts are in
/// <see cref="DeviceProfileTexts"/>, whose category these build on.
/// </summary>
public static class DeviceProfileUiTexts
{
    private static readonly TextCategory category = DeviceProfileTexts.Category;

    public static readonly TextDefinition Title = category.Text("Title", "Device profiles");

    public static readonly TextDefinition EditTitle = category.Text("EditTitle", "Edit device profile");

    public static readonly TextDefinition SearchPlaceholder = category.Text("SearchPlaceholder", "Search name or system title…");

    public static readonly TextDefinition KeySet = category.Text("KeySet", "Set");

    public static readonly TextDefinition KeyNotSet = category.Text("KeyNotSet", "Not set");

    public static readonly TextDefinition Keys = category.Text("Keys", "Keys");

    public static readonly TextDefinition KeysHint =
        category.Text("KeysHint", "Keys are write-only: they are stored encrypted and never shown. Set keys replaces the ones you enter.");

    public static readonly TextDefinition SetKeys = category.Text("SetKeys", "Set keys");

    public static readonly TextDefinition KeyFieldHint = category.Text("KeyFieldHint", "32 hexadecimal digits. Leave blank to keep the stored key.");

    public static readonly TextDefinition KeysSaved = category.Text("KeysSaved", "Keys saved.");

    public static readonly TextDefinition KeysChanged = category.Text(
        "KeysChanged", "The profile changed while this dialog was open. What you typed is kept: save again to apply it.");

    public static readonly TextDefinition OpenMissing = category.Text("OpenMissing", "Open missing profiles");

    public static readonly TextDefinition OpenMissingExplained = category.Text(
        "OpenMissingExplained",
        "Opens a Pending profile for every device in the current scope that has none: devices created before device profiles "
        + "existed, or whose profile could not open for lack of a connection profile. Retired devices are left alone.");

    public static readonly TextDefinition OpenMissingDone = category.Text("OpenMissingDone", "Opened {Count} device profiles.");
}
