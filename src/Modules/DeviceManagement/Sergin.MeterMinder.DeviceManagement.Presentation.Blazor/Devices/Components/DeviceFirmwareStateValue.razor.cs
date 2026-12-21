using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// A device's firmware state as a chip, drawn by the generated detail view in place of the plain value: the icon and the
/// word, never the colour alone. A mismatch (<see cref="FirmwareState.Differs"/> or <see cref="FirmwareState.Unknown"/>) is
/// a warning, a match is a success, the other states are neutral.
/// </summary>
public sealed partial class DeviceFirmwareStateValue
{
    /// <summary>What the generated view hands a field component: the loaded record.</summary>
    [Parameter]
    public AggregateViewContext? Context { get; set; }

    /// <summary>The field's value, a <see cref="FirmwareState"/>.</summary>
    [Parameter]
    public object? Value { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private FirmwareState? State => Value is FirmwareState state ? state : null;

    private static Color ColorOf(FirmwareState state) => state switch
    {
        FirmwareState.Differs or FirmwareState.Unknown => Color.Warning,
        FirmwareState.Matches => Color.Success,
        _ => Color.Default,
    };

    private static string IconOf(FirmwareState state) => state switch
    {
        FirmwareState.Differs or FirmwareState.Unknown => Icons.Material.Outlined.WarningAmber,
        FirmwareState.Matches => Icons.Material.Outlined.CheckCircle,
        FirmwareState.NoVersionsDefined => Icons.Material.Outlined.RemoveCircleOutline,
        FirmwareState.NotExpected => Icons.Material.Outlined.Info,
        _ => Icons.Material.Outlined.HelpOutline,
    };
}
