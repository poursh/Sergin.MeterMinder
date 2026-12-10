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

    public static readonly TextDefinition SearchPlaceholder = category.Text("SearchPlaceholder", "Search device, name, model or system title…");

    public static readonly TextDefinition KeySet = category.Text("KeySet", "Set");

    public static readonly TextDefinition KeyNotSet = category.Text("KeyNotSet", "Not set");

    public static readonly TextDefinition Keys = category.Text("Keys", "Keys");

    public static readonly TextDefinition KeysHint =
        category.Text(
            "KeysHint",
            "Keys are write-only: they are stored encrypted and never shown. A key the device does not hold is its model's default. "
            + "Set keys replaces the ones you enter; Clear returns a key to the model's default.");

    public static readonly TextDefinition SetKeys = category.Text("SetKeys", "Set keys");

    /// <summary>The detail page's action that returns a profile to its model's connection profile.</summary>
    public static readonly TextDefinition ClearConnectionProfile = category.Text("ClearConnectionProfile", "Clear connection profile");

    public static readonly TextDefinition ClearEncryptionKey = category.Text("ClearEncryptionKey", "Clear encryption key");

    public static readonly TextDefinition ClearAuthenticationKey = category.Text("ClearAuthenticationKey", "Clear authentication key");

    public static readonly TextDefinition ClearMasterKey = category.Text("ClearMasterKey", "Clear master key");

    public static readonly TextDefinition ClearKeyConfirmTitle = category.Text("ClearKeyConfirmTitle", "Clear key");

    public static readonly TextDefinition ClearKeyConfirm = category.Text(
        "ClearKeyConfirm", "The device will use its model's default key, or have none and stay Pending until a key is set.");

    public static readonly TextDefinition Clear = category.Text("Clear", "Clear");

    public static readonly TextDefinition KeyCleared = category.Text("KeyCleared", "Key cleared.");

    public static readonly TextDefinition KeyFieldHint = category.Text("KeyFieldHint", "32 hexadecimal digits. Leave blank to keep the stored key.");

    public static readonly TextDefinition KeysSaved = category.Text("KeysSaved", "Keys saved.");

    public static readonly TextDefinition KeysChanged = category.Text(
        "KeysChanged", "The profile changed while this dialog was open. What you typed is kept: save again to apply it.");

    public static readonly TextDefinition Sync = category.Text("Sync", "Sync from Device Management");

    public static readonly TextDefinition SyncExplained = category.Text(
        "SyncExplained",
        "Copies the device and model names the Connector shows from Device Management, and opens a Pending profile for every "
        + "device that has none. It reads the devices in the current scope only: run it at the root to sync the whole fleet. "
        + "Retired devices are left alone.");

    public static readonly TextDefinition SyncDone = category.Text(
        "SyncDone", "Copied {Devices} devices and {Models} models; opened {Opened} device profiles and {ModelsOpened} device model profiles.");
}
