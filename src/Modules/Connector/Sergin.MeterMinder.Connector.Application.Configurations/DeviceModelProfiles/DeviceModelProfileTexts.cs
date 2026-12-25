using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;

/// <summary>
/// The DeviceModelProfile aggregate's texts: its fields (the commands', the detail's and the list's), its name and the
/// device standards' names; the pages' texts are <c>DeviceModelProfileUiTexts</c>, in the Blazor RCL. The key fields' labels
/// and the key format error are the device profile's (<c>DeviceProfileTexts</c>): a default key is the same kind of value.
/// </summary>
public static class DeviceModelProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "DeviceModelProfiles");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly FieldText ModelName = Category.Field("ModelName", "Model");

    public static readonly FieldText ManufacturerName = Category.Field("ManufacturerName", "Manufacturer");

    public static readonly FieldText Standard = Category.Field(
        "Standard", "Device standard", hint: "FID2 derives each device's system title from its name; Generic takes it as entered.");

    public static readonly EnumTexts<DeviceStandardCode> StandardValues = Category.Values(
        (DeviceStandardCode.Generic, "Generic", null),
        (DeviceStandardCode.Fid2, "FID2", null),
        (DeviceStandardCode.GoldcardDcu, "Goldcard DCU", null));

    public static readonly FieldText ConnectionProfileId = Category.Field(
        "ConnectionProfileId", "Connection profile", hint: "Left empty, the model's devices take the default connection profile.");

    public static readonly FieldText ConnectionProfileName = Category.Field("ConnectionProfileName", "Connection profile");

    public static readonly FieldText EncryptionKeySet = Category.Field("EncryptionKeySet", "Default encryption key");

    public static readonly FieldText AuthenticationKeySet = Category.Field("AuthenticationKeySet", "Default authentication key");

    public static readonly FieldText MasterKeySet = Category.Field("MasterKeySet", "Default master key");

    public static readonly FieldText PasswordSet = Category.Field("PasswordSet", "Password");

    public static readonly FieldText DeviceCount = Category.Field("DeviceCount", "Devices");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Device model profile");

    /// <summary><c>SetFirmwareConnectionCommandValidator</c>: the firmware version is not a live version of this model.</summary>
    public static readonly TextDefinition FirmwareNotOfModel = errors.Text(
        "FirmwareNotOfModel", "This firmware version is not one of the versions of this device model.");

    /// <summary><c>UpdateDeviceModelProfileCommandValidator</c>: the standard is for gateways and the model is not known to be one.</summary>
    public static readonly TextDefinition GoldcardForGatewaysOnly = errors.Text(
        "GoldcardForGatewaysOnly", "Goldcard DCU is only for gateway/DCU models.");
}
