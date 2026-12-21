using Microsoft.AspNetCore.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Pages;

/// <summary>
/// The device profile list, which opens already filtered from a link (<see cref="DeviceProfileListLink"/>). <c>firmware</c> is
/// read as text, since a malformed value in a <c>Guid</c> parameter would fail the page. The filters, with their chip labels, are
/// resolved before the list renders, so the chips read "{model} · {version}" as soon as the rows load.
/// </summary>
public sealed partial class DeviceProfileListPage
{
    private IReadOnlyList<InitialListFilter> initialFilters = [];
    private bool ready;

    [SupplyParameterFromQuery(Name = "firmware")]
    public string? Firmware { get; set; }

    [SupplyParameterFromQuery(Name = "differs")]
    public string? Differs { get; set; }

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        initialFilters = await DeviceProfileListLink.FiltersAsync(Dispatcher, Localizer, Firmware, Differs);
        ready = true;
    }
}
