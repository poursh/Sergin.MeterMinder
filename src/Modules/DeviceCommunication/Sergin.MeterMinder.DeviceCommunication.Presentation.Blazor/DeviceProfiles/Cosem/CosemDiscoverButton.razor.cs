using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>The Discover button of the COSEM page: it starts the read of the meter's association object_list.</summary>
public sealed partial class CosemDiscoverButton
{
    /// <summary>The command key the button carries in <c>data-command</c>.</summary>
    internal const string Key = "discover";

    /// <summary>True while the Discover read runs: a spinner replaces the label.</summary>
    [Parameter]
    public bool Sending { get; set; }

    /// <summary>True while another request is under way.</summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>Extra CSS classes for the button.</summary>
    [Parameter]
    public string? Class { get; set; }

    [Parameter]
    public EventCallback OnClick { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;
}
