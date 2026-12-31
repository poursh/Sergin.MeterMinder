using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;

/// <summary>
/// The ConnectionProfile aggregate's texts: its fields (a list column reads the field of its <c>ConnectionProfileListFields</c>
/// id), its name, and its validators' own messages; the pages' texts are <c>ConnectionProfileUiTexts</c>, in the Blazor RCL.
/// </summary>
public static class ConnectionProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceCommunication", "ConnectionProfiles");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly FieldText Name = Category.Field("Name", "Name");

    public static readonly FieldText ClientSap = Category.Field("ClientSap", "Client SAP", hint: "Usually 1, the management client.");

    public static readonly FieldText ClientSystemTitle =
        Category.Field("ClientSystemTitle", "Client system title", hint: "Eight ASCII characters.");

    public static readonly FieldText SecurityPolicy =
        Category.Field("SecurityPolicy", "Security policy", hint: "0 none, 1 authenticated, 2 encrypted, 3 both.");

    public static readonly FieldText ResponseTimeout = Category.Field("ResponseTimeout", "Response timeout (seconds)");

    public static readonly FieldText MaxPduSize = Category.Field("MaxPduSize", "Maximum PDU size");

    public static readonly FieldText IsDefault = Category.Field("IsDefault", "Default");

    public static readonly FieldText MaxParallelAssociations = Category.Field(
        "MaxParallelAssociations",
        "Meters served at once behind a gateway",
        hint: "1 serves meters one after another. More interleaves them: use it only for a gateway that supports it. "
            + "Applies at the gateway's next connection.");

    public static readonly FieldText ClockTimeZone = Category.Field(
        "ClockTimeZone",
        "Clock time zone",
        hint: "Such as Asia/Tehran. Meters get their local time. Leave empty to send UTC.");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Connection profile");

    /// <summary><c>Create/UpdateConnectionProfileCommandValidator</c>: the client system title is not eight ASCII characters.</summary>
    public static readonly TextDefinition ClientSystemTitleFormat =
        errors.Text("ClientSystemTitleFormat", "The client system title must be exactly eight ASCII characters.");

    /// <summary><c>Create/UpdateConnectionProfileCommandValidator</c>: this machine knows no time zone with the id.</summary>
    public static readonly TextDefinition ClockTimeZoneUnknown =
        errors.Text("ClockTimeZoneUnknown", "There is no time zone with this id. Enter one such as Asia/Tehran.");

    /// <summary><c>DeleteConnectionProfileCommandValidator</c>: a live device profile or device model profile still uses the record.</summary>
    public static readonly TextDefinition InUse =
        errors.Text("InUse", "This connection profile is still used by a device profile; move those device profiles to another connection profile first.");

    /// <summary>
    /// <c>Delete/UpdateConnectionProfileCommandValidator</c>: the record is the default, and a live device profile takes it
    /// because neither it nor its model profile names a connection profile.
    /// </summary>
    public static readonly TextDefinition DefaultInherited =
        errors.Text("DefaultInherited", "This is the default connection profile, and device profiles that name none use it; make another connection profile the default first.");
}
