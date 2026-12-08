using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate.Pages;

/// <summary>The route for the generated connection settings edit view, shown as a page.</summary>
public sealed partial class ConnectionSettingsEditPage
{
    [Parameter]
    public Guid Id { get; set; }
}
