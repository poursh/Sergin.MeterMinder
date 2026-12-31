using Microsoft.AspNetCore.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Pages;

/// <summary>
/// The device profile list, which opens already filtered from a link (<see cref="DeviceProfileListLink"/>). <c>firmware</c> is
/// read as text, since a malformed value in a <c>Guid</c> parameter would fail the page. The filters, with their chip labels, are
/// resolved before the list renders, so the chips read "{model} · {version}" as soon as the rows load. Blazor keeps this page for
/// a navigation to the same route (the menu entry, or a link to another firmware), so the filters are worked out again whenever
/// the query values change, and the list is built again with them. A render with the same values leaves the list alone: it keeps
/// the filters the person has removed.
/// </summary>
public sealed partial class DeviceProfileListPage
{
    private IReadOnlyList<InitialListFilter> initialFilters = [];
    private (string? Firmware, string? Differs)? resolvedFor;
    private int generation;
    private bool ready;

    [SupplyParameterFromQuery(Name = "firmware")]
    public string? Firmware { get; set; }

    [SupplyParameterFromQuery(Name = "differs")]
    public string? Differs { get; set; }

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        (string? Firmware, string? Differs) values = (Firmware, Differs);

        if (resolvedFor == values)
        {
            return;
        }

        resolvedFor = values;
        IReadOnlyList<InitialListFilter> resolved = await DeviceProfileListLink.FiltersAsync(Dispatcher, Localizer, values.Firmware, values.Differs);

        // Another navigation came while the lookup ran: its filters are the ones to show, whichever lookup ends last.
        if (resolvedFor != values)
        {
            return;
        }

        initialFilters = resolved;
        generation++;
        ready = true;
    }
}
