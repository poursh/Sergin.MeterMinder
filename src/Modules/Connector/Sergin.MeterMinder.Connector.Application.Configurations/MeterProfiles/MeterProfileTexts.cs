using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;

/// <summary>
/// The MeterProfile aggregate's texts: its fields (the commands', the detail's and the list's), its name, its status
/// values and its own error messages; the pages' texts are <c>MeterProfileUiTexts</c>, in the Blazor RCL.
/// </summary>
public static class MeterProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "MeterProfiles");

    private static readonly TextCategory errors = Category.Child("Errors");

    private static readonly TextCategory statuses = Category.Child("Statuses");

    public static readonly FieldText DeviceId = Category.Field("DeviceId", "Device");

    public static readonly FieldText LogicalDeviceName = Category.Field(
        "LogicalDeviceName", "Logical device name", hint: "FID2: three letters, then 13 digits, such as SRG0010712345678.");

    public static readonly FieldText SystemTitleHex = Category.Field("SystemTitleHex", "System title");

    public static readonly FieldText ConnectionSettingsId = Category.Field("ConnectionSettingsId", "Connection settings");

    public static readonly FieldText ConnectionSettingsName = Category.Field("ConnectionSettingsName", "Connection settings");

    public static readonly FieldText Status = Category.Field("Status", "Status");

    public static readonly FieldText EncryptionKeySet = Category.Field("EncryptionKeySet", "Encryption key");

    public static readonly FieldText AuthenticationKeySet = Category.Field("AuthenticationKeySet", "Authentication key");

    public static readonly FieldText MasterKeySet = Category.Field("MasterKeySet", "Master key");

    public static readonly FieldText HighestPushCounter = Category.Field("HighestPushCounter", "Highest push counter");

    public static readonly FieldText LastReadAtUtc = Category.Field("LastReadAtUtc", "Last read");

    public static readonly FieldText EncryptionKeyHex = Category.Field("EncryptionKeyHex", "Encryption key");

    public static readonly FieldText AuthenticationKeyHex = Category.Field("AuthenticationKeyHex", "Authentication key");

    public static readonly FieldText MasterKeyHex = Category.Field("MasterKeyHex", "Master key");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Meter profile");

    public static readonly TextDefinition Pending = statuses.Text("Pending", "Pending");

    public static readonly TextDefinition Ready = statuses.Text("Ready", "Ready");

    /// <summary><c>UpdateMeterProfileCommandValidator</c>: the name is not an FID2 logical device name.</summary>
    public static readonly TextDefinition LogicalDeviceNameFormat =
        errors.Text("LogicalDeviceNameFormat", "The logical device name must be three upper-case letters and 13 digits (FID2).");

    /// <summary><c>SetMeterKeysCommandValidator</c>: a key given is not 32 hex digits.</summary>
    public static readonly TextDefinition KeyFormat = errors.Text("KeyFormat", "A key is 32 hexadecimal digits (16 bytes).");

    /// <summary><c>OpenMissingMeterProfilesCommandHandler</c>: a device has neither model settings nor a default record to open on.</summary>
    public static readonly TextDefinition NoSettings = errors.Text(
        "NoSettings",
        "No connection settings record is the default, and some devices' models have none of their own: mark one record the default first.");

    /// <summary><c>OpenMissingMeterProfilesCommandHandler</c>: a profile was opened or named elsewhere during the run, which saved nothing.</summary>
    public static readonly TextDefinition OpenedMeanwhile = errors.Text(
        "OpenedMeanwhile",
        "Profiles were opened meanwhile, so this run opened none. Run it again.");
}
