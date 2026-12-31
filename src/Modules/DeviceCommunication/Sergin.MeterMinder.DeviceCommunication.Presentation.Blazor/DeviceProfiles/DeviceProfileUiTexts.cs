using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;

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

    public static readonly TextDefinition SetPassword = category.Text("SetPassword", "Set password");

    public static readonly TextDefinition ClearPassword = category.Text("ClearPassword", "Clear password");

    public static readonly TextDefinition ClearPasswordConfirm = category.Text(
        "ClearPasswordConfirm", "The device will use its model's password, or have none and stay Pending until a password is set.");

    public static readonly TextDefinition PasswordSaved = category.Text("PasswordSaved", "Password saved.");

    public static readonly TextDefinition PasswordCleared = category.Text("PasswordCleared", "Password cleared.");

    /// <summary>In place of a meter's keys, when its gateway signs in for it.</summary>
    public static readonly TextDefinition NoKeysNeeded = category.Text(
        "NoKeysNeeded", "The DCU signs in to this meter. No keys are needed here.");

    public static readonly TextDefinition Sync = category.Text("Sync", "Sync from Device Management");

    public static readonly TextDefinition ConnectionTitle = category.Text("ConnectionTitle", "Connection");

    public static readonly TextDefinition FromDeviceCommunication = category.Text("FromDeviceCommunication", "From Device Communication");

    public static readonly TextDefinition NotOpened = category.Text(
        "NotOpened", "Communication profile not opened yet. It opens when Device Communication receives the new device.");

    public static readonly TextDefinition NotPermittedHere = category.Text(
        "NotPermittedHere", "You may not see communication settings in this scope.");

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

    /// <summary>Read now stops following a run that still waits, as behind a busy gateway.</summary>
    public static readonly TextDefinition ReadContinues = category.Text(
        "ReadContinues", "The read is not finished yet. It continues in the background: reload the page later to see its result.");

    /// <summary>The gateway a meter is reached through.</summary>
    public static readonly TextDefinition Gateway = category.Text("Gateway", "Gateway/DCU");

    /// <summary>In place of the gateway's name, when it is deleted or in a scope the reader cannot see.</summary>
    public static readonly TextDefinition GatewayHidden = category.Text("GatewayHidden", "Cannot be seen from here");

    /// <summary>The device has a connection of its own to a Connector.</summary>
    public static readonly TextDefinition Connected = category.Text("Connected", "Connected");

    public static readonly TextDefinition NotConnected = category.Text("NotConnected", "Not connected");

    /// <summary>When the connection of a <see cref="Connected"/> device started.</summary>
    public static readonly TextDefinition ConnectedSince = category.Text("ConnectedSince", "since {Time}");

    /// <summary>For a meter under a gateway: whether the gateway reaches the meter is not known.</summary>
    public static readonly TextDefinition GatewayConnected = category.Text("GatewayConnected", "Gateway connected");

    public static readonly TextDefinition GatewayNotConnected = category.Text("GatewayNotConnected", "Gateway not connected");

    public static readonly TextDefinition GatewayNetworkId = category.Text("GatewayNetworkId", "Gateway network id");

    public static readonly TextDefinition MetersServedAtOnce = category.Text("MetersServedAtOnce", "Meters served at once");

    public static readonly TextDefinition ServedOneByOne = category.Text("ServedOneByOne", "{Count} (one after another)");

    public static readonly TextDefinition ServedInterleaved = category.Text("ServedInterleaved", "{Count} (interleaved)");

    /// <summary>For a gateway that shares one sign-in with its meters, whatever its connection profile's limit.</summary>
    public static readonly TextDefinition ServedOneOnly = category.Text("ServedOneOnly", "1 (fixed for this kind of DCU)");

    /// <summary>The list, on a gateway's panel, of its meters and their addresses.</summary>
    public static readonly TextDefinition MeterAddresses = category.Text("MeterAddresses", "Meter addresses");

    public static readonly TextDefinition SetAddress = category.Text("SetAddress", "Set address");

    public static readonly TextDefinition ChangeAddress = category.Text("ChangeAddress", "Change address");

    /// <summary>What a screen reader hears for Set address in a list of meters.</summary>
    public static readonly TextDefinition SetAddressOf = category.Text("SetAddressOf", "Set address of {DeviceId}");

    public static readonly TextDefinition ChangeAddressOf = category.Text("ChangeAddressOf", "Change address of {DeviceId}");

    public static readonly TextDefinition AddressTitle = category.Text("AddressTitle", "Address of {DeviceId}");

    public static readonly TextDefinition AddressIntro = category.Text(
        "AddressIntro", "How the gateway/DCU {Gateway} finds this meter on its own network.");

    /// <summary><see cref="AddressIntro"/> for a gateway the reader cannot see.</summary>
    public static readonly TextDefinition AddressIntroHidden = category.Text(
        "AddressIntroHidden", "How the gateway/DCU finds this meter on its own network.");

    public static readonly TextDefinition NetworkIdRange = category.Text("NetworkIdRange", "Enter a number from 0 to 255.");

    /// <summary>A meter's address on a DCU that knows its meters by number, in place of the physical address.</summary>
    public static readonly TextDefinition MeterNumber = category.Text("MeterNumber", "Meter number");

    /// <summary>What a meter number must be: the field's hint, and its error.</summary>
    public static readonly TextDefinition MeterNumberFormat = category.Text("MeterNumberFormat", "Enter 1 to 32 characters in ASCII.");

    public static readonly TextDefinition BytesSent = category.Text("BytesSent", "Bytes sent: {Bytes}");

    public static readonly TextDefinition AddressSaved = category.Text("AddressSaved", "Address saved.");

    /// <summary>The meter was unregistered or moved while its address was being typed, which was for the gateway before.</summary>
    public static readonly TextDefinition GatewayChanged = category.Text(
        "GatewayChanged", "The meter's gateway/DCU changed meanwhile, so the address was not saved.");
}
