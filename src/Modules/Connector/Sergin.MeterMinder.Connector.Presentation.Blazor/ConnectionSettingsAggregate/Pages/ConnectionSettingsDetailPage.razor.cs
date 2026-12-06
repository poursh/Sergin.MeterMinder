using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate.Pages;

/// <summary>The route for the generated connection settings detail view, shown as a page.</summary>
public sealed partial class ConnectionSettingsDetailPage
{
    [Parameter]
    public Guid Id { get; set; }
}
