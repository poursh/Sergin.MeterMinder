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

    public static readonly TextDefinition ConnectionTitle = category.Text("ConnectionTitle", "Connection");

    public static readonly TextDefinition FromConnector = category.Text("FromConnector", "From Connector");

    public static readonly TextDefinition NotOpened = category.Text(
        "NotOpened", "Connector profile not opened yet. It opens when the Connector receives the new device.");

    public static readonly TextDefinition NotPermittedHere = category.Text(
        "NotPermittedHere", "You may not see Connector settings in this scope.");

    public static readonly TextDefinition EditConnection = category.Text("EditConnection", "Edit connection");

    public static readonly TextDefinition History = category.Text("History", "History");

    public static readonly TextDefinition Setting = category.Text("Setting", "Setting");

    public static readonly TextDefinition EffectiveValue = category.Text("EffectiveValue", "Effective value");

    public static readonly TextDefinition ComesFrom = category.Text("ComesFrom", "Comes from");

    public static readonly TextDefinition LastPushCounter = category.Text("LastPushCounter", "Last push counter");

    public static readonly TextDefinition PendingBecause = category.Text("PendingBecause", "Pending because");

    /// <summary>Where a derived value comes from: the system title under a standard that derives it from the name.</summary>
    public static readonly TextDefinition Derived = category.Text("Derived", "Derived");

    public static readonly TextDefinition NeverRead = category.Text("NeverRead", "Never");

    public static readonly TextDefinition InheritConnectionProfile = category.Text("InheritConnectionProfile", "Inherit from model");

    public static readonly TextDefinition ConnectionSaved = category.Text("ConnectionSaved", "Connection saved.");

    /// <summary>What a Save refused for a reason no field shows says: the profile is gone, Device Management is silent, or the like.</summary>
    public static readonly TextDefinition ConnectionNotSaved = category.Text(
        "ConnectionNotSaved", "The change could not be saved. The profile may be gone or out of your reach, or Device Management did not answer. Reload and try again.");

    public static readonly TextDefinition ConnectionProfileCleared = category.Text(
        "ConnectionProfileCleared", "Connection profile cleared.");

    public static readonly TextDefinition SystemTitleDerivedHint = category.Text(
        "SystemTitleDerivedHint", "The system title follows from the name for this device standard.");

    /// <summary>The source of a connection profile the device's model names for its expected firmware.</summary>
    public static readonly TextDefinition FromFirmware = category.Text("FromFirmware", "From firmware {Version}");

    public static readonly TextDefinition FirmwareTitle = category.Text("FirmwareTitle", "Firmware");

    public static readonly TextDefinition ExpectedFirmware = category.Text("ExpectedFirmware", "Expected");

    public static readonly TextDefinition ReportedFirmware = category.Text("ReportedFirmware", "Reported by the meter");

    public static readonly TextDefinition NoneExpected = category.Text("NoneExpected", "None expected");

    public static readonly TextDefinition NotCopiedYet = category.Text("NotCopiedYet", "Not copied yet");

    public static readonly TextDefinition NotReadYet = category.Text("NotReadYet", "Not read yet");

    public static readonly TextDefinition ReadAt = category.Text("ReadAt", "read {Time}");

    public static readonly TextDefinition ReadNow = category.Text("ReadNow", "Read now");
}
