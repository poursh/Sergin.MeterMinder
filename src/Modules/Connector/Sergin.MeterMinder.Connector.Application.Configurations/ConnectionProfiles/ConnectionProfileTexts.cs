using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;

/// <summary>
/// The ConnectionProfile aggregate's texts: its fields (a list column reads the field of its <c>ConnectionProfileListFields</c>
/// id), its name, and its validators' own messages; the pages' texts are <c>ConnectionProfileUiTexts</c>, in the Blazor RCL.
/// </summary>
public static class ConnectionProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "ConnectionProfiles");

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

    public static readonly FieldText DeviceModelId = Category.Field("DeviceModelId", "Device model");

    public static readonly FieldText DeviceModelIds = Category.Field("DeviceModelIds", "Default for models");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Connection profile");

    /// <summary><c>Create/UpdateConnectionProfileCommandValidator</c>: the client system title is not eight ASCII characters.</summary>
    public static readonly TextDefinition ClientSystemTitleFormat =
        errors.Text("ClientSystemTitleFormat", "The client system title must be exactly eight ASCII characters.");

    /// <summary><c>DeleteConnectionProfileCommandValidator</c>: a live device profile still uses the record.</summary>
    public static readonly TextDefinition InUse =
        errors.Text("InUse", "This connection profile is still used by a device profile; move those device profiles to another connection profile first.");

    /// <summary><c>AddModelDefaultCommandValidator</c>: another live record is already the default for the model.</summary>
    public static readonly TextDefinition ModelMappedElsewhere =
        errors.Text("ModelMappedElsewhere", "Another connection profile is already the default for this model; remove it there first.");
}
