using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates.DetailPanelProbes;

public sealed partial class PanelChildDetailPage
{
    [Parameter]
    public Guid RootId { get; set; }

    [Parameter]
    public Guid Id { get; set; }
}
