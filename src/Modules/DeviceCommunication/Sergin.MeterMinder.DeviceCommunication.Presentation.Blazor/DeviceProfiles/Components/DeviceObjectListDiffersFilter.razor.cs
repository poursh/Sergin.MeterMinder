using Microsoft.AspNetCore.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The device profile list's object list filter: a switch. On, it sends <c>equals "true"</c> for the <c>objectListDiffers</c> list
/// field, which keeps the profiles whose object list state is <c>Differs</c>; off, it clears the filter. A filter component of a
/// Text list field (<c>string? Value</c>, <c>ValueChanged</c>); it names the value for the chip.
/// </summary>
public sealed partial class DeviceObjectListDiffersFilter : IListTextFilterLabel
{
    /// <summary>The value the list's <c>objectListDiffers</c> filter takes, and the link's <c>differs=true</c> becomes.</summary>
    internal const string DifferValue = "true";

    [Parameter]
    public string? Value { get; set; }

    [Parameter]
    public EventCallback<string?> ValueChanged { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    public string? LabelOf(string value) => value == DifferValue ? Localizer.Text(ShellTexts.Values.Yes) : null;

    private Task OnChangedAsync(bool on) => ValueChanged.InvokeAsync(on ? DifferValue : null);
}
