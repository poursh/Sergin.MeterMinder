namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor;

/// <summary>The module's own texts that belong to no aggregate: its menu title (the drawer group).</summary>
public static class DeviceCommunicationUiTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceCommunication");

    public static readonly TextDefinition MenuTitle = Category.Text("MenuTitle", "Device Communication");
}
