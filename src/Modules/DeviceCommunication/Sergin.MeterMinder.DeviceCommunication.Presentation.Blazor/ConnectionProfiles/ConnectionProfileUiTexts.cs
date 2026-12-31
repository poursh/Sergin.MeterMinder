using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.ConnectionProfiles;

/// <summary>
/// The texts only the Blazor pages show. The fields, the name and the error texts are in <see cref="ConnectionProfileTexts"/>,
/// whose category these build on.
/// </summary>
public static class ConnectionProfileUiTexts
{
    private static readonly TextCategory category = ConnectionProfileTexts.Category;

    public static readonly TextDefinition Title = category.Text("Title", "Connection profiles");

    public static readonly TextDefinition New = category.Text("New", "New connection profile");

    public static readonly TextDefinition EditTitle = category.Text("EditTitle", "Edit connection profile");

    public static readonly TextDefinition SearchPlaceholder = category.Text("SearchPlaceholder", "Search name or client system title…");

    public static readonly TextDefinition DeleteTitle = category.Text("DeleteTitle", "Delete connection profile");

    public static readonly TextDefinition DeleteConfirm =
        category.Text("DeleteConfirm", "Delete {Name}? It disappears from every list and page.");

    public static readonly TextDefinition DeleteManyTitle = category.Text("DeleteManyTitle", "Delete connection profiles");

    public static readonly TextDefinition DeleteManyConfirm =
        category.Text("DeleteManyConfirm", "Delete {Count} connection profiles? They disappear from every list and page.");

}
