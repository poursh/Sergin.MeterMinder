using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;

/// <summary>The FirmwareObjectList aggregate's texts.</summary>
public static class FirmwareObjectListTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceCommunication", "FirmwareObjectLists");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Firmware object list");

    /// <summary>The interface class of an object: its label in the firmware page's table and dialog, and in the validation text.</summary>
    public static readonly FieldText ClassId = Category.Field("ClassId", "Class");

    public static readonly FieldText Obis = Category.Field("Obis", "OBIS code");

    /// <summary>The interface class version of an object.</summary>
    public static readonly FieldText Version = Category.Field("Version", "Version");

    /// <summary>The firmware version is not a live copy: unknown, or removed in DeviceManagement.</summary>
    public static readonly TextDefinition FirmwareNotLive = errors.Text("FirmwareNotLive", "This firmware version is not available.");

    /// <summary>A device's list would become the list of a firmware version the device does not expect.</summary>
    public static readonly TextDefinition FirmwareNotExpected = errors.Text(
        "FirmwareNotExpected", "The device does not expect this firmware version.");

    /// <summary><c>PromoteBlock.NoExpectedFirmware</c>. The five blocks say why a device's list cannot become its firmware's.</summary>
    public static readonly TextDefinition NoExpectedFirmware = errors.Text(
        "NoExpectedFirmware", "The device has no expected firmware.");

    /// <summary><c>PromoteBlock.FirmwareNotReported</c>.</summary>
    public static readonly TextDefinition FirmwareNotReported = errors.Text(
        "FirmwareNotReported", "The meter has not reported its firmware yet.");

    /// <summary><c>PromoteBlock.FirmwareDiffers</c>.</summary>
    public static readonly TextDefinition FirmwareDiffers = errors.Text(
        "FirmwareDiffers", "The meter reports firmware {Reported}, but {Expected} is expected.");

    /// <summary><c>PromoteBlock.NotDiscovered</c>.</summary>
    public static readonly TextDefinition NotDiscovered = errors.Text(
        "NotDiscovered", "The meter's objects have not been read yet. Discover first.");

    /// <summary><c>PromoteBlock.DiscoveredUnderOther</c>: another firmware, or one nobody knows.</summary>
    public static readonly TextDefinition DiscoveredUnderOther = errors.Text(
        "DiscoveredUnderOther", "The meter's objects were not read under the firmware it reports now. Discover again.");

    /// <summary>The version already has a list: a list is created once, then edited or replaced.</summary>
    public static readonly TextDefinition ListExists = errors.Text("ListExists", "This firmware version already has an object list.");

    /// <summary>A list was to start from a device's objects and from the standard's.</summary>
    public static readonly TextDefinition OneSourceOnly = errors.Text(
        "OneSourceOnly", "Take the objects from a device or from the standard, not from both.");

    public static readonly TextDefinition StandardListsNothing = errors.Text(
        "StandardListsNothing", "The model's device standard lists no objects.");

    public static readonly TextDefinition ObisInvalid = errors.Text(
        "ObisInvalid", "An OBIS code has six groups of 0 to 255, like 1-0:1.8.0.255.");

    /// <summary>Adding an object the list holds already, in any version.</summary>
    public static readonly TextDefinition ObjectExists = errors.Text("ObjectExists", "The list already holds this object.");

    /// <summary>Removing or changing an object the list does not hold.</summary>
    public static readonly TextDefinition ObjectNotInList = errors.Text("ObjectNotInList", "The list does not hold this object.");
}
