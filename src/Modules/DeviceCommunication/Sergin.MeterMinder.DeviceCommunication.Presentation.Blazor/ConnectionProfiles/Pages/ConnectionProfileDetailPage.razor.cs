using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.ConnectionProfiles.Pages;

/// <summary>The route for the generated connection profile detail view, shown as a page.</summary>
public sealed partial class ConnectionProfileDetailPage
{
    [Parameter]
    public Guid Id { get; set; }
}
