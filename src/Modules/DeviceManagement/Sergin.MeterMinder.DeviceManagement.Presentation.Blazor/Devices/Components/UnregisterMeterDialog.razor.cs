using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// Confirms <see cref="UnregisterDeviceFromGatewayCommand"/> and sends it at the version the panel read. It closes whatever the
/// answer: a refusal shows as a notification and the panel reads the meter again, since a meter that changed may be under
/// another gateway than the one the person confirmed.
/// </summary>
public sealed partial class UnregisterMeterDialog
{
    private bool busy;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The meter's internal id.</summary>
    [Parameter]
    [EditorRequired]
    public Guid MeterId { get; set; }

    /// <summary>The version the panel read the meter at.</summary>
    [Parameter]
    [EditorRequired]
    public RowVersion MeterVersion { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    // Internal, not private: a test may confirm as the button does.
    internal async Task ConfirmAsync()
    {
        if (busy)
        {
            return;
        }

        busy = true;

        try
        {
            await MudDialog.HoldOpenAsync();

            ErrorOr<Versioned<UnregisterDeviceFromGatewayCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new UnregisterDeviceFromGatewayCommand(new DeviceIntenralId(MeterId)), MeterVersion);

            if (result.IsError)
            {
                ErrorPresenter.Notify(result.Errors);
                MudDialog.Cancel();
                return;
            }

            Snackbar.Add(Localizer.Text(DeviceUiTexts.Unregistered), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
