using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.ConnectionProfiles.Pages;

/// <summary>The route for the generated connection profile edit view, shown as a page.</summary>
public sealed partial class ConnectionProfileEditPage
{
    [Parameter]
    public Guid Id { get; set; }
}
