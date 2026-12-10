using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceModelProfiles.Pages;

/// <summary>The route for the generated device model profile detail view, shown as a page.</summary>
public sealed partial class DeviceModelProfileDetailPage
{
    [Parameter]
    public Guid Id { get; set; }
}
