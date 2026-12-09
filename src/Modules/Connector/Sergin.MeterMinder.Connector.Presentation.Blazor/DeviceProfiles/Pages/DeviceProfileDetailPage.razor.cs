using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Pages;

/// <summary>The route for the generated device profile detail view, shown as a page.</summary>
public sealed partial class DeviceProfileDetailPage
{
    [Parameter]
    public Guid Id { get; set; }
}
