using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles;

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

    public static readonly TextDefinition ModelUnknown = category.Text(
        "ModelUnknown", "Device Communication does not know this model's manufacturer yet. Run Sync to fix it.");

    public static readonly TextDefinition SetKeys = category.Text("SetKeys", "Set default keys");

    public static readonly TextDefinition ClearEncryptionKey = category.Text("ClearEncryptionKey", "Clear encryption key");

    public static readonly TextDefinition ClearAuthenticationKey = category.Text("ClearAuthenticationKey", "Clear authentication key");

    public static readonly TextDefinition ClearMasterKey = category.Text("ClearMasterKey", "Clear master key");

    public static readonly TextDefinition ClearKeyConfirmTitle = category.Text("ClearKeyConfirmTitle", "Clear default key");

    public static readonly TextDefinition ClearKeyConfirm = category.Text(
        "ClearKeyConfirm", "The model's devices that use this default key will have none, and stay Pending until a key is set.");

    public static readonly TextDefinition Clear = category.Text("Clear", "Clear");

    public static readonly TextDefinition KeyCleared = category.Text("KeyCleared", "Default key cleared.");

    public static readonly TextDefinition ClearPasswordConfirm = category.Text(
        "ClearPasswordConfirm", "The model's devices that use this password will have none, and stay Pending until a password is set.");

    public static readonly TextDefinition ConnectionTitle = category.Text("ConnectionTitle", "Connection");

    public static readonly TextDefinition FromDeviceCommunication = category.Text("FromDeviceCommunication", "From Device Communication");

    public static readonly TextDefinition EditConnection = category.Text("EditConnection", "Edit connection");

    public static readonly TextDefinition History = category.Text("History", "History");

    public static readonly TextDefinition NotOpened = category.Text(
        "NotOpened",
        "Communication profile not opened yet. Until it opens, the model's devices follow the Generic standard with no default keys.");

    public static readonly TextDefinition Inherit = category.Text(
        "Inherit", "{Inheriting} of {Devices} devices inherit these keys. Changing a key resets their push counters.");

    /// <summary><see cref="Inherit"/> for a model whose devices sign in with a password.</summary>
    public static readonly TextDefinition InheritPassword = category.Text(
        "InheritPassword", "{Inheriting} of {Devices} devices inherit this password.");

    public static readonly TextDefinition DefaultConnectionProfile = category.Text("DefaultConnectionProfile", "The default");

    public static readonly TextDefinition ConnectionSaved = category.Text("ConnectionSaved", "Connection saved.");

    public static readonly TextDefinition DefaultConnectionProfileOption = category.Text(
        "DefaultConnectionProfileOption", "Use the default connection profile");

    public static readonly TextDefinition FirmwareConnectionsTitle = category.Text("FirmwareConnectionsTitle", "Connection profile per firmware");

    public static readonly TextDefinition FirmwareVersion = category.Text("FirmwareVersion", "Firmware version");

    public static readonly TextDefinition FirmwareConnectionProfile = category.Text("FirmwareConnectionProfile", "Connection profile");

    public static readonly TextDefinition FromModel = category.Text("FromModel", "From model");

    public static readonly TextDefinition NoFirmwareVersions = category.Text(
        "NoFirmwareVersions", "Device Communication has no firmware version of this model yet. Devices take the model's connection profile.");

    public static readonly TextDefinition SetFirmwareConnection = category.Text("SetFirmwareConnection", "Set");

    public static readonly TextDefinition ChangeFirmwareConnection = category.Text("ChangeFirmwareConnection", "Change");

    public static readonly TextDefinition SetFirmwareConnectionTitle = category.Text(
        "SetFirmwareConnectionTitle", "Connection profile for firmware {Version}");

    public static readonly TextDefinition FirmwareConnectionSaved = category.Text("FirmwareConnectionSaved", "Firmware connection saved.");

    public static readonly TextDefinition FirmwareConnectionCleared = category.Text("FirmwareConnectionCleared", "Firmware connection cleared.");
}
