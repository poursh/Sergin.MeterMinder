using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate;

/// <summary>
/// The texts only the Blazor pages show. The fields, the name and the error texts are in <see cref="ConnectionSettingsTexts"/>,
/// whose category these build on.
/// </summary>
public static class ConnectionSettingsUiTexts
{
    private static readonly TextCategory category = ConnectionSettingsTexts.Category;

    public static readonly TextDefinition Title = category.Text("Title", "Connection settings");

    public static readonly TextDefinition New = category.Text("New", "New connection settings");

    public static readonly TextDefinition EditTitle = category.Text("EditTitle", "Edit connection settings");

    public static readonly TextDefinition SearchPlaceholder = category.Text("SearchPlaceholder", "Search name or client system title…");

    public static readonly TextDefinition DeleteTitle = category.Text("DeleteTitle", "Delete connection settings");

    public static readonly TextDefinition DeleteConfirm =
        category.Text("DeleteConfirm", "Delete {Name}? It disappears from every list and page.");

    public static readonly TextDefinition DeleteManyTitle = category.Text("DeleteManyTitle", "Delete connection settings");

    public static readonly TextDefinition DeleteManyConfirm =
        category.Text("DeleteManyConfirm", "Delete {Count} connection settings? They disappear from every list and page.");

    public static readonly TextDefinition ModelDefaultsEmpty =
        category.Text("ModelDefaultsEmpty", "No device model uses these settings by default; their devices take the default record.");

    public static readonly TextDefinition Manufacturer = category.Text("Manufacturer", "Manufacturer");

    public static readonly TextDefinition AddModel = category.Text("AddModel", "Add model");

    public static readonly TextDefinition ModelName = category.Text("ModelName", "{Manufacturer} / {Model}");
}
