using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// Opens the two dialogs a gateway's page and a meter's page share, and waits until they close. While one sends, it is held
/// open: MudBlazor closes a dialog on Escape or a click outside whatever its content is doing, and the answer would be lost.
/// </summary>
internal static class GatewayDialogs
{
    private static readonly DialogOptions options = new() { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };

    /// <summary>Picks meters to register under a gateway, or the gateway to register a meter under, by the kind of <paramref name="device"/>.</summary>
    public static async Task ShowRegisterMetersAsync(this IDialogService dialogs, IStringLocalizer localizer, DeviceQueryResponse device)
    {
        TextDefinition title = device.Kind == DeviceKind.Gateway ? DeviceUiTexts.RegisterMetersTitle : DeviceUiTexts.RegisterUnderGatewayTitle;

        IDialogReference dialog = await dialogs.ShowAsync<RegisterMetersDialog>(
            localizer.Text(title, new { device.DeviceId }),
            new DialogParameters<RegisterMetersDialog> { { register => register.Device, device } },
            options);

        await dialog.Result;
    }

    public static async Task ShowUnregisterMeterAsync(
        this IDialogService dialogs, IStringLocalizer localizer, Guid meterId, string deviceId, RowVersion version)
    {
        IDialogReference dialog = await dialogs.ShowAsync<UnregisterMeterDialog>(
            localizer.Text(DeviceUiTexts.UnregisterTitle, new { DeviceId = deviceId }),
            new DialogParameters<UnregisterMeterDialog>
            {
                { unregister => unregister.MeterId, meterId },
                { unregister => unregister.MeterVersion, version },
            },
            options);

        await dialog.Result;
    }

    public static Task HoldOpenAsync(this IMudDialogInstance dialog) =>
        dialog.SetOptionsAsync(options with { CloseOnEscapeKey = false, BackdropClick = false });

    public static Task LetCloseAsync(this IMudDialogInstance dialog) => dialog.SetOptionsAsync(options);
}
