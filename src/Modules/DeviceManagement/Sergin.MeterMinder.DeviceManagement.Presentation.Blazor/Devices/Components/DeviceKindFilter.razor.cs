using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// The device list's type filter: a filter component of the <c>kind</c> Text list field (<c>string? Value</c>,
/// <c>ValueChanged</c>), whose value is the stored name of a <see cref="DeviceKind"/>; it names the value for the chip.
/// </summary>
public sealed partial class DeviceKindFilter : IListTextFilterLabel
{
    [Parameter]
    public string? Value { get; set; }

    [Parameter]
    public EventCallback<string?> ValueChanged { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    public string LabelOf(string value) => Localizer.Text(DeviceTexts.KindValues.For(DeviceKindNames.Parse(value)));
}
