using Microsoft.AspNetCore.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// The device list's firmware mismatch filter: a switch. On, it sends <c>equals "true"</c> for the <c>firmwareMismatch</c> list
/// field, which keeps the devices that are <c>Differs</c> or <c>Unknown</c> in the current scope; off, it clears the filter. A
/// filter component of a Text list field (<c>string? Value</c>, <c>ValueChanged</c>); it names the value for the chip.
/// </summary>
public sealed partial class DeviceFirmwareMismatchFilter : IListTextFilterLabel
{
    private const string MismatchValue = "true";

    [Parameter]
    public string? Value { get; set; }

    [Parameter]
    public EventCallback<string?> ValueChanged { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    public string? LabelOf(string value) =>
        value == MismatchValue ? Localizer.Text(DeviceUiTexts.FirmwareMismatchOn) : null;

    private Task OnChangedAsync(bool on) => ValueChanged.InvokeAsync(on ? MismatchValue : null);
}
