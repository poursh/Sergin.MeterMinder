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
}
