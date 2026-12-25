using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices;

/// <summary>
/// The texts only the Blazor pages show. The fields, the name and the error texts are in <see cref="DeviceTexts"/>,
/// whose category these build on, so each key is the one the Application layer declared before.
/// </summary>
public static class DeviceUiTexts
{
    private static readonly TextCategory category = DeviceTexts.Category;

    private static readonly TextCategory overview = category.Child("Overview");

    public static readonly TextDefinition Title = category.Text("Title", "Devices");

    public static readonly TextDefinition New = category.Text("New", "New device");

    public static readonly TextDefinition EditTitle = category.Text("EditTitle", "Edit device");

    public static readonly TextDefinition SelectManufacturerFirst =
        category.Text("SelectManufacturerFirst", "Select a manufacturer first");

    public static readonly TextDefinition SearchPlaceholder = category.Text("SearchPlaceholder", "Search device ID or model…");

    public static readonly TextDefinition DeleteTitle = category.Text("DeleteTitle", "Delete device");

    public static readonly TextDefinition DeleteConfirm =
        category.Text("DeleteConfirm", "Delete {DeviceId}? It disappears from every list and page.");

    public static readonly TextDefinition DeleteManyTitle = category.Text("DeleteManyTitle", "Delete devices");

    public static readonly TextDefinition DeleteManyConfirm =
        category.Text("DeleteManyConfirm", "Delete {Count} devices? They disappear from every list and page.");

    public static readonly TextDefinition ReadProfile = category.Text("ReadProfile", "Read profile");

    /// <summary>The device detail's link to the Connector's COSEM commands page.</summary>
    public static readonly TextDefinition CosemCommands = category.Text("CosemCommands", "COSEM commands");

    /// <summary>What the applied mismatch filter's chip reads after the field's name: "Firmware mismatch: Yes".</summary>
    public static readonly TextDefinition FirmwareMismatchOn = category.Text("FirmwareMismatchOn", "Yes");

    /// <summary>What the detail shows for the reported firmware when the meter reported none.</summary>
    public static readonly TextDefinition NotReported = category.Text("NotReported", "Not reported");

    /// <summary>The title of the Firmware panel on the device's page.</summary>
    public static readonly TextDefinition FirmwareTitle = category.Text("FirmwareTitle", "Firmware");

    /// <summary>The caption after the panel's title that says which module the panel comes from.</summary>
    public static readonly TextDefinition FirmwareSource = category.Text("FirmwareSource", "DeviceManagement");

    public static readonly TextDefinition ExpectedFirmware = category.Text("ExpectedFirmware", "Expected firmware");

    public static readonly TextDefinition ExpectedNotSet = category.Text("ExpectedNotSet", "Not set");

    public static readonly TextDefinition SetExpectedFirmware = category.Text("SetExpectedFirmware", "Set expected firmware");

    public static readonly TextDefinition ReleasedOn = category.Text("ReleasedOn", "released {Date}");

    /// <summary>The reported firmware with the time it last changed (the Connector publishes only on a change); {Reported} is the version, {When} a date and time.</summary>
    public static readonly TextDefinition ReportedSince = category.Text("ReportedSince", "{Reported} · since {When}");

    public static readonly TextDefinition FirmwareOption = category.Text("FirmwareOption", "{Version} · {Date}");

    public static readonly TextDefinition NoFirmwareVersions =
        category.Text("NoFirmwareVersions", "This device's model has no firmware versions yet. Add them on the model's page.");

    public static readonly TextDefinition ExpectedFirmwareSaved = category.Text("ExpectedFirmwareSaved", "Expected firmware saved");

    /// <summary>Shown in the dialog after a stale answer: the chosen version is kept and the next save is sent at the current version.</summary>
    public static readonly TextDefinition DeviceChanged =
        category.Text("DeviceChanged", "The device changed after this dialog opened. Your choice is kept; save again to apply it.");

    /// <summary>The title of the Meters panel on a gateway's page; <c>{Count}</c> is the number of meters it lists.</summary>
    public static readonly TextDefinition GatewayMetersTitle = category.Text("GatewayMetersTitle", "Meters ({Count})");

    public static readonly TextDefinition GatewayMetersEmpty =
        category.Text("GatewayMetersEmpty", "No meters are registered under this gateway/DCU yet.");

    /// <summary>Shown when none of the gateway's meters is listed and some are in other scopes.</summary>
    public static readonly TextDefinition GatewayMetersNoneSeen =
        category.Text("GatewayMetersNoneSeen", "No meters of this gateway/DCU can be seen from here.");

    public static readonly TextDefinition OneMeterInOtherScopes =
        category.Text("OneMeterInOtherScopes", "1 more meter is in a scope you cannot see from here.");

    public static readonly TextDefinition MetersInOtherScopes =
        category.Text("MetersInOtherScopes", "{Count} more meters are in scopes you cannot see from here.");

    /// <summary>The title of the panel on a meter's page that shows its gateway.</summary>
    public static readonly TextDefinition GatewayTitle = category.Text("GatewayTitle", "Gateway/DCU");

    /// <summary>Followed by a link that shows the gateway's device id.</summary>
    public static readonly TextDefinition ReachedThrough =
        category.Text("ReachedThrough", "This meter is reached through this gateway/DCU:", "Followed by a link to the gateway.");

    public static readonly TextDefinition ReachedThroughHidden =
        category.Text("ReachedThroughHidden", "This meter is under a gateway/DCU that cannot be seen from here.");

    public static readonly TextDefinition ConnectsDirectly = category.Text("ConnectsDirectly", "This meter connects directly.");

    public static readonly TextDefinition RegisterMeters = category.Text("RegisterMeters", "Register meters");

    public static readonly TextDefinition RegisterMetersTitle = category.Text("RegisterMetersTitle", "Register meters under {DeviceId}");

    public static readonly TextDefinition RegisterUnderGateway =
        category.Text("RegisterUnderGateway", "Register under a gateway/DCU");

    public static readonly TextDefinition RegisterUnderGatewayTitle =
        category.Text("RegisterUnderGatewayTitle", "Register {DeviceId} under a gateway/DCU");

    public static readonly TextDefinition RegisterWarning = category.Text(
        "RegisterWarning",
        "This changes the record in MeterMinder only. The DCU is not told. Make sure the DCU itself is set up to serve this meter. "
        + "Then enter the meter's address in its Connection panel.");

    public static readonly TextDefinition FreeMeters = category.Text("FreeMeters", "Meters that are under no gateway/DCU");

    public static readonly TextDefinition Gateways = category.Text("Gateways", "Gateways/DCUs");

    public static readonly TextDefinition NothingToRegister = category.Text("NothingToRegister", "Nothing found.");

    public static readonly TextDefinition MoreToRegister =
        category.Text("MoreToRegister", "Showing {Shown} of {Total}. Search to find the others.");

    public static readonly TextDefinition Register = category.Text("Register", "Register");

    /// <summary>The confirm button once meters are picked.</summary>
    public static readonly TextDefinition RegisterCount = category.Text("RegisterCount", "Register {Count}");

    public static readonly TextDefinition Registered = category.Text("Registered", "{Count} registered");

    /// <summary>Heads the refused meters, each with its reason.</summary>
    public static readonly TextDefinition NotRegistered = category.Text("NotRegistered", "Not registered:");

    /// <summary>Notifies one refused meter when the dialog that would list it is gone.</summary>
    public static readonly TextDefinition MeterNotRegistered =
        category.Text("MeterNotRegistered", "{DeviceId} was not registered: {Reason}");

    public static readonly TextDefinition Unregister = category.Text("Unregister", "Unregister");

    /// <summary>What a screen reader hears for the Unregister button of one row.</summary>
    public static readonly TextDefinition UnregisterMeter = category.Text("UnregisterMeter", "Unregister {DeviceId}");

    public static readonly TextDefinition UnregisterTitle = category.Text("UnregisterTitle", "Unregister {DeviceId}?");

    public static readonly TextDefinition UnregisterWarning = category.Text(
        "UnregisterWarning",
        "This changes the record in MeterMinder only. The DCU is not told and may still serve this meter. "
        + "The address in the Connection panel is cleared.");

    public static readonly TextDefinition UnregisterEffect =
        category.Text("UnregisterEffect", "After this, MeterMinder expects the meter to connect directly.");

    public static readonly TextDefinition Unregistered = category.Text("Unregistered", "Meter unregistered");

    public static readonly TextDefinition OverviewDevices = overview.Text("Devices", "Devices");

    public static readonly TextDefinition OverviewInScope = overview.Text("InScope", "in this scope");

    public static readonly TextDefinition OverviewModelsInUse = overview.Text("ModelsInUse", "Models in use");

    public static readonly TextDefinition OverviewOfTotal = overview.Text("OfTotal", "of {Total}");

    public static readonly TextDefinition OverviewManufacturers = overview.Text("Manufacturers", "Manufacturers");

    public static readonly TextDefinition OverviewInCatalog = overview.Text("InCatalog", "in the catalog");

    public static readonly TextDefinition OverviewAdded = overview.Text("Added", "Added · 30d");

    public static readonly TextDefinition OverviewAddedCount =
        overview.Text("AddedCount", "+{Count}", "The number of devices added in the last 30 days.");

    public static readonly TextDefinition OverviewLastMonth = overview.Text("LastMonth", "last 30 days");

    public static readonly TextDefinition SummaryDevices =
        overview.Text("SummaryDevices", "devices", "Follows the device count in the collapsed overview line.");

    public static readonly TextDefinition SummaryModelsInUse =
        overview.Text("SummaryModelsInUse", "models in use", "Follows the count of models in use in the collapsed overview line.");
}
