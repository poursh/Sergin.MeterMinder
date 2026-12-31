using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The meters of a gateway and their addresses there, on the gateway's Connection panel, so many meters are finished on one page.
/// Read again when <see cref="Generation"/> moves and after the address dialog closes, however it closed, so the next address is
/// sent at the version of the row as shown.
/// </summary>
public sealed partial class GatewayAddressList
{
    private SerginProblem? problem;
    private (Guid Gateway, int Generation)? loadedFor;
    private bool busy;

    /// <summary>DeviceManagement's id of the gateway.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GatewayDeviceId { get; set; }

    /// <summary>The gateway's id as people see it.</summary>
    [Parameter]
    [EditorRequired]
    public string GatewayDeviceIdText { get; set; } = default!;

    /// <summary>Whether the reader may update device profiles on the current scope.</summary>
    [Parameter]
    public bool CanUpdate { get; set; }

    /// <summary>Whether the gateway knows its meters by number, so their addresses are shown and typed as text.</summary>
    [Parameter]
    public bool AddressIsText { get; set; }

    /// <summary>Moves each time the panel reads its record.</summary>
    [Parameter]
    public int Generation { get; set; }

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IDialogService DialogService { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    internal IReadOnlyList<GatewayAddressItem> Items { get; private set; } = [];

    private string NotSet => Localizer.Text(DeviceProfileTexts.ValueSourceValues.For(ValueSource.NotSet));

    protected override async Task OnParametersSetAsync()
    {
        if (loadedFor == (GatewayDeviceId, Generation))
        {
            return;
        }

        loadedFor = (GatewayDeviceId, Generation);
        await LoadAsync();
    }

    // The busy flag holds from the click to the reload, so a double click opens one dialog and no action uses a stale row.
    internal async Task SetAddressAsync(GatewayAddressItem meter)
    {
        if (busy)
        {
            return;
        }

        busy = true;

        try
        {
            await DialogService.ShowSetGatewayAddressAsync(
                Localizer,
                new GatewayMeterAddress(
                    meter.ProfileId, RowVersion.Create(meter.Version), meter.DeviceIdText, GatewayDeviceId, GatewayDeviceIdText,
                    meter.NetworkId, meter.PhysicalAddress, AddressIsText));
            await LoadAsync();
        }
        finally
        {
            busy = false;
        }
    }

    // A gateway that is gone or out of reach has no list, as its page has no panel.
    private async Task LoadAsync()
    {
        ErrorOr<IReadOnlyList<GatewayAddressItem>> result = await Dispatcher.SendAsync(new GetGatewayAddressesQueryCommand(GatewayDeviceId));

        Items = result.IsError ? [] : result.Value;
        problem = result.IsError && result.FirstError.Type is not (ErrorType.NotFound or ErrorType.Forbidden)
            ? ErrorPresenter.Present(result.FirstError)
            : null;
    }

    private static bool IsReady(GatewayAddressItem meter) => meter.Status == nameof(DeviceProfileStatus.Ready);
}
