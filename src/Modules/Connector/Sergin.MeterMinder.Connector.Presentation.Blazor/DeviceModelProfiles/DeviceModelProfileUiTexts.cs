using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceModelProfiles;

/// <summary>
/// The texts only the device model profile pages show. The fields, the name and the standards' names are in
/// <see cref="DeviceModelProfileTexts"/>, whose category these build on; the key fields' labels, Set and Not set are the
/// device profile pages' (<c>DeviceProfileTexts</c>, <c>DeviceProfileUiTexts</c>).
/// </summary>
public static class DeviceModelProfileUiTexts
{
    private static readonly TextCategory category = DeviceModelProfileTexts.Category;

    public static readonly TextDefinition Title = category.Text("Title", "Device model profiles");

    public static readonly TextDefinition EditTitle = category.Text("EditTitle", "Edit device model profile");

    public static readonly TextDefinition SearchPlaceholder = category.Text("SearchPlaceholder", "Search model or manufacturer…");

    public static readonly TextDefinition Keys = category.Text("Keys", "Default keys");

    public static readonly TextDefinition KeysHint = category.Text(
        "KeysHint",
        "The model's devices that hold no key of their own use these. Keys are write-only: they are stored encrypted and never "
        + "shown. Changing the encryption or authentication key makes those devices accept their counter from zero again.");

    public static readonly TextDefinition SetKeys = category.Text("SetKeys", "Set default keys");

    public static readonly TextDefinition ClearEncryptionKey = category.Text("ClearEncryptionKey", "Clear encryption key");

    public static readonly TextDefinition ClearAuthenticationKey = category.Text("ClearAuthenticationKey", "Clear authentication key");

    public static readonly TextDefinition ClearMasterKey = category.Text("ClearMasterKey", "Clear master key");

    public static readonly TextDefinition ClearKeyConfirmTitle = category.Text("ClearKeyConfirmTitle", "Clear default key");

    public static readonly TextDefinition ClearKeyConfirm = category.Text(
        "ClearKeyConfirm", "The model's devices that use this default key will have none, and stay Pending until a key is set.");

    public static readonly TextDefinition Clear = category.Text("Clear", "Clear");

    public static readonly TextDefinition KeyCleared = category.Text("KeyCleared", "Default key cleared.");

    public static readonly TextDefinition ConnectionTitle = category.Text("ConnectionTitle", "Connection");

    public static readonly TextDefinition FromConnector = category.Text("FromConnector", "From Connector");

    public static readonly TextDefinition EditConnection = category.Text("EditConnection", "Edit connection");

    public static readonly TextDefinition History = category.Text("History", "History");

    public static readonly TextDefinition NotOpened = category.Text(
        "NotOpened",
        "Connector profile not opened yet. Until it opens, the model's devices follow the Generic standard with no default keys.");

    public static readonly TextDefinition Inherit = category.Text(
        "Inherit", "{Inheriting} of {Devices} devices inherit these keys. Changing a key resets their push counters.");

    public static readonly TextDefinition DefaultConnectionProfile = category.Text("DefaultConnectionProfile", "The default");

    public static readonly TextDefinition ConnectionSaved = category.Text("ConnectionSaved", "Connection saved.");

    public static readonly TextDefinition DefaultConnectionProfileOption = category.Text(
        "DefaultConnectionProfileOption", "Use the default connection profile");
}
