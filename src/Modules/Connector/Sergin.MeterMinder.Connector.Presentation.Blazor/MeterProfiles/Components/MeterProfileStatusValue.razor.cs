using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.MeterProfiles.Components;

/// <summary>The status field of the meter profile detail and list: Pending or Ready, as a declared text.</summary>
public sealed partial class MeterProfileStatusValue
{
    [Parameter]
    public AggregateViewContext? Context { get; set; }

    /// <summary>The status as the query reads it, <see cref="MeterProfileStatus"/>'s name.</summary>
    [Parameter]
    public object? Value { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private string Text => (Value as string) switch
    {
        nameof(MeterProfileStatus.Ready) => Localizer.Text(MeterProfileTexts.Ready),
        nameof(MeterProfileStatus.Pending) => Localizer.Text(MeterProfileTexts.Pending),
        _ => string.Empty,
    };
}
