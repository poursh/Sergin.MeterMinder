using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.MeterProfiles.Pages;

/// <summary>The route for the generated meter profile edit view, shown as a page.</summary>
public sealed partial class MeterProfileEditPage
{
    [Parameter]
    public Guid Id { get; set; }
}
