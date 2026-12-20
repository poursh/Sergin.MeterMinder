using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates.DetailPanelProbes;

public sealed partial class PanelRootDetailPage
{
    [Parameter]
    public Guid Id { get; set; }
}
