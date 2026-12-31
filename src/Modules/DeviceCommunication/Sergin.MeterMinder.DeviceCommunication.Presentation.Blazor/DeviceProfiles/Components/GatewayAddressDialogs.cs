using MudBlazor;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>A meter under a gateway as the panel read it: what the address dialog starts from and sends.</summary>
/// <param name="ProfileId">The meter's device profile.</param>
/// <param name="Version">The version the profile was read at.</param>
/// <param name="DeviceIdText">The meter's id as people see it.</param>
/// <param name="GatewayDeviceId">DeviceManagement's id of the gateway the address is for.</param>
/// <param name="GatewayDeviceIdText">The gateway's id as people see it; null when the reader cannot see the gateway.</param>
/// <param name="NetworkId">Null while the meter has no address.</param>
/// <param name="PhysicalAddress">Null while the meter has no address.</param>
/// <param name="AddressIsText">Whether the gateway knows its meters by number: the address is then typed as that text, not as hex.</param>
public sealed record GatewayMeterAddress(
    Guid ProfileId,
    RowVersion Version,
    string DeviceIdText,
    Guid GatewayDeviceId,
    string? GatewayDeviceIdText,
    byte? NetworkId,
    string? PhysicalAddress,
    bool AddressIsText = false);

/// <summary>
/// Opens the address dialog a meter's panel and a gateway's address list share, and waits until it closes. While it sends, it is
/// held open, as the password dialog is: MudBlazor closes a dialog on Escape or a click outside whatever its content is doing, and the answer would be lost.
/// </summary>
internal static class GatewayAddressDialogs
{
    private static readonly DialogOptions options = new() { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };

    public static async Task ShowSetGatewayAddressAsync(this IDialogService dialogs, IStringLocalizer localizer, GatewayMeterAddress meter)
    {
        IDialogReference dialog = await dialogs.ShowAsync<SetGatewayAddressDialog>(
            localizer.Text(DeviceProfileUiTexts.AddressTitle, new { DeviceId = meter.DeviceIdText }),
            new DialogParameters<SetGatewayAddressDialog> { { address => address.Meter, meter } },
            options);

        await dialog.Result;
    }

    public static Task HoldOpenAsync(this IMudDialogInstance dialog) =>
        dialog.SetOptionsAsync(options with { CloseOnEscapeKey = false, BackdropClick = false });

    public static Task LetCloseAsync(this IMudDialogInstance dialog) => dialog.SetOptionsAsync(options);
}
