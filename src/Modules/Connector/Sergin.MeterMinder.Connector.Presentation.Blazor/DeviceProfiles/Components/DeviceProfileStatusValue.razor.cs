using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>The status field of the device profile detail and list: Pending or Ready, as a declared text.</summary>
public sealed partial class DeviceProfileStatusValue
{
    [Parameter]
    public AggregateViewContext? Context { get; set; }

    /// <summary>The status as the query reads it, <see cref="DeviceProfileStatus"/>'s name.</summary>
    [Parameter]
    public object? Value { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private string Text => (Value as string) switch
    {
        nameof(DeviceProfileStatus.Ready) => Localizer.Text(DeviceProfileTexts.Ready),
        nameof(DeviceProfileStatus.Pending) => Localizer.Text(DeviceProfileTexts.Pending),
        _ => string.Empty,
    };
}
