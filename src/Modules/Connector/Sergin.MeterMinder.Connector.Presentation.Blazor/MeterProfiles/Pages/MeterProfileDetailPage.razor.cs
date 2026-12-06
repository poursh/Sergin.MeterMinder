using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.MeterProfiles.Pages;

/// <summary>The route for the generated meter profile detail view, shown as a page.</summary>
public sealed partial class MeterProfileDetailPage
{
    [Parameter]
    public Guid Id { get; set; }
}
