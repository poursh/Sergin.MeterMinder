using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The status field of the device profile detail and list: Pending or Ready, as a declared text. On the detail a Pending
/// profile's reason shows under it as its value text, so the reason shows only while the profile is Pending; a list row
/// carries no reason.
/// </summary>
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

    private string? ReasonText =>
        Value as string == nameof(DeviceProfileStatus.Pending)
        && Context?.Record is DeviceProfileQueryResponse { PendingReason: { } reason }
            ? Localizer.Text(DeviceProfileTexts.PendingReasonValues.For(reason))
            : null;
}
