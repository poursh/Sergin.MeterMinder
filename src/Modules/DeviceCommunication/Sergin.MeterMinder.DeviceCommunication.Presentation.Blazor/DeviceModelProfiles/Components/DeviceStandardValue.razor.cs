using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;

/// <summary>The standard field of the generated model profile views: the standard's name, in place of its code.</summary>
public sealed partial class DeviceStandardValue
{
    [Parameter]
    public AggregateViewContext? Context { get; set; }

    /// <summary>The standard's code as text, as the generated views read it.</summary>
    [Parameter]
    public object? Value { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private DeviceStandardRegistry Standards { get; set; } = default!;

    [Inject]
    private TextCatalog Texts { get; set; } = default!;

    private string Text => Value is string code ? Localizer.Text(Texts.NameOf(Standards.Get(new DeviceStandardCode(code)))) : string.Empty;
}
