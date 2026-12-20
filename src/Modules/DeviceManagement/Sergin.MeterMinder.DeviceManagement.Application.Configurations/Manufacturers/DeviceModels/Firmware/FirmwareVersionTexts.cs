using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware;

/// <summary>
/// The texts of a device model's firmware versions, a category nested under <see cref="DeviceModelTexts"/>: the
/// fields, the name, and the errors raised about a version. <see cref="VersionInUse"/> is the text
/// <c>Manufacturer.AddFirmware</c> and <c>UpdateFirmware</c> name through <c>ManufacturerErrorKeys.FirmwareVersionInUse</c>.
/// </summary>
public static class FirmwareVersionTexts
{
    public static readonly TextCategory Category = DeviceModelTexts.Category.Child("FirmwareVersions");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly FieldText Version = Category.Field("Version", "Version");

    public static readonly FieldText ReleaseDate = Category.Field("ReleaseDate", "Release date");

    public static readonly FieldText Note = Category.Field("Note", "Note");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Firmware version");

    /// <summary><c>RemoveFirmwareVersionCommandValidator</c>: a device still expects the version.</summary>
    public static readonly TextDefinition InUse =
        errors.Text("InUse", "A device still expects this firmware version; change those devices first.");

    /// <summary>The model already has a firmware version of that text (<c>ManufacturerErrorKeys.FirmwareVersionInUse</c>).</summary>
    public static readonly TextDefinition VersionInUse = errors.Text("VersionInUse", "'Version' is already in use.");
}
