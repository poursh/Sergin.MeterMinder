namespace Sergin.MeterMinder.Connector.Presentation.Blazor;

/// <summary>The module's own texts that belong to no aggregate: its menu title (the drawer group).</summary>
public static class ConnectorUiTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector");

    public static readonly TextDefinition MenuTitle = Category.Text("MenuTitle", "Connector");
}
