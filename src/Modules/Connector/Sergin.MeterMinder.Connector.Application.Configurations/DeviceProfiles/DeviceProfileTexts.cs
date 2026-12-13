using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;

/// <summary>
/// The DeviceProfile aggregate's texts: its fields (the commands', the detail's and the list's), its name, its status
/// values and its own error messages; the pages' texts are <c>DeviceProfileUiTexts</c>, in the Blazor RCL.
/// </summary>
public static class DeviceProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "DeviceProfiles");

    private static readonly TextCategory errors = Category.Child("Errors");

    private static readonly TextCategory statuses = Category.Child("Statuses");

    public static readonly FieldText DeviceId = Category.Field("DeviceId", "Device");

    public static readonly FieldText DeviceIdText = Category.Field("DeviceIdText", "Device");

    public static readonly FieldText ModelName = Category.Field("ModelName", "Model");

    public static readonly FieldText ManufacturerName = Category.Field("ManufacturerName", "Manufacturer");

    public static readonly FieldText LogicalDeviceName = Category.Field(
        "LogicalDeviceName", "Logical device name", hint: "FID2: three letters, then 13 digits, such as SRG0010712345678.");

    public static readonly FieldText SystemTitleHex = Category.Field("SystemTitleHex", "System title");

    public static readonly FieldText ConnectionProfileId = Category.Field("ConnectionProfileId", "Connection profile");

    public static readonly FieldText ConnectionProfileName = Category.Field("ConnectionProfileName", "Connection profile");

    public static readonly FieldText Status = Category.Field("Status", "Status");

    public static readonly FieldText PendingReason = Category.Field("PendingReason", "Pending because");

    public static readonly EnumTexts<DeviceProfilePendingReason> PendingReasonValues = Category.Values(
        (DeviceProfilePendingReason.NoName, "No name", null),
        (DeviceProfilePendingReason.NameInvalidForStandard, "Name not valid for the device standard", null),
        (DeviceProfilePendingReason.NoSystemTitle, "No system title", null),
        (DeviceProfilePendingReason.SystemTitleInUse, "System title used by another device", null),
        (DeviceProfilePendingReason.KeyMissing, "A key is missing", null));

    public static readonly FieldText Standard = Category.Field("Standard", "Device standard");

    /// <summary>The standard's names on the device profile pages; the same words as the model profile's.</summary>
    public static readonly EnumTexts<DeviceStandardCode> StandardValues = Category.Values(
        (DeviceStandardCode.Generic, "Generic", null),
        (DeviceStandardCode.Fid2, "FID2", null));

    public static readonly FieldText ConnectionProfileSource = Category.Field("ConnectionProfileSource", "Connection profile from");

    /// <summary>Where a value the detail shows comes from; <c>Default</c> is the connection profile's only.</summary>
    public static readonly EnumTexts<ValueSource> ValueSourceValues = Category.Values(
        (ValueSource.Own, "Own", null),
        (ValueSource.FromModel, "From model", null),
        (ValueSource.Default, "Default", null),
        (ValueSource.NotSet, "Not set", null));

    public static readonly FieldText EncryptionKeySet = Category.Field("EncryptionKeySet", "Encryption key");

    public static readonly FieldText AuthenticationKeySet = Category.Field("AuthenticationKeySet", "Authentication key");

    public static readonly FieldText MasterKeySet = Category.Field("MasterKeySet", "Master key");

    public static readonly FieldText HighestPushCounter = Category.Field("HighestPushCounter", "Highest push counter");

    public static readonly FieldText LastReadAtUtc = Category.Field("LastReadAtUtc", "Last read");

    public static readonly FieldText EncryptionKeyHex = Category.Field("EncryptionKeyHex", "Encryption key");

    public static readonly FieldText AuthenticationKeyHex = Category.Field("AuthenticationKeyHex", "Authentication key");

    public static readonly FieldText MasterKeyHex = Category.Field("MasterKeyHex", "Master key");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Device profile");

    public static readonly TextDefinition Pending = statuses.Text("Pending", "Pending");

    public static readonly TextDefinition Ready = statuses.Text("Ready", "Ready");

    /// <summary><c>SetDeviceKeysCommandValidator</c>: a key given is not 32 hex digits.</summary>
    public static readonly TextDefinition KeyFormat = errors.Text("KeyFormat", "A key is 32 hexadecimal digits (16 bytes).");

    /// <summary>
    /// <c>SyncFromDeviceManagementCommandHandler</c>: a profile was opened or named, or a copied row written, elsewhere during
    /// the attempt, which saved nothing. The task retries it; the run fails with it only when no attempt is left.
    /// </summary>
    public static readonly TextDefinition ChangedMeanwhile = errors.Text(
        "ChangedMeanwhile",
        "Device profiles or names were written meanwhile, so this attempt saved nothing. It is tried again.");

    /// <summary><c>DeviceStandardErrorKeys.NameInvalid</c>: the name is not valid for the device's standard.</summary>
    public static readonly TextDefinition NameInvalidForStandard = errors.Text(
        "NameInvalidForStandard", "'{PropertyName}' is not a valid name for this device standard.");

    /// <summary><c>DeviceStandardErrorKeys.SystemTitleRequired</c>: a standard that does not derive the title was given none.</summary>
    public static readonly TextDefinition SystemTitleRequired = errors.Text(
        "SystemTitleRequired", "A system title is required for this device standard.");

    /// <summary><c>UpdateDeviceProfileCommandValidator</c>: a title entered is not 16 hex digits.</summary>
    public static readonly TextDefinition SystemTitleFormat = errors.Text(
        "SystemTitleFormat", "A system title is 16 hexadecimal digits (8 bytes).");

    /// <summary><c>UpdateDeviceProfileCommandValidator</c>: a title entered for a device whose standard derives it.</summary>
    public static readonly TextDefinition SystemTitleDerived = errors.Text(
        "SystemTitleDerived", "The system title follows from the name for this device standard.");
}
