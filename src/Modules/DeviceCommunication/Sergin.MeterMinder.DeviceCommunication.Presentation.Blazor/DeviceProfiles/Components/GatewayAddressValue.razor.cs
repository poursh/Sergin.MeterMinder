using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>A meter's address on its gateway, on the meter's panel and in the gateway's address list.</summary>
public sealed partial class GatewayAddressValue
{
    /// <summary>The stored address in hex; null while the meter has none.</summary>
    [Parameter]
    [EditorRequired]
    public string? Address { get; set; }

    /// <summary>Whether the gateway knows its meters by number, the ASCII text of the address.</summary>
    [Parameter]
    public bool AddressIsText { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;
}
