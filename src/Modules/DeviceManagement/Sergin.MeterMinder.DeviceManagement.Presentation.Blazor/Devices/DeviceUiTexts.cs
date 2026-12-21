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
