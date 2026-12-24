using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// The Meters panel on a gateway's page (panel key <c>dm.device</c>); a meter's page gets no panel. The meters are read again
/// when the page's generation moves and after a dialog closes, however it closed, so an Unregister is sent at the version of
/// the row as shown. The actions show to a reader who may update devices on the current scope.
/// </summary>
public sealed partial class GatewayMetersPanel
{
    private PanelState state = PanelState.Loading;
    private SerginProblem? problem;
    private (Guid RecordId, int Generation)? loadedFor;
    private DeviceQueryResponse? gateway;
    private int inOtherScopes;
    private bool canUpdate;
    private bool busy;

    private enum PanelState
    {
        Loading,
        Hidden,
        Failed,
        Loaded,
    }

    /// <summary>The page's record (the device's internal id) and generation.</summary>
    [Parameter]
    [EditorRequired]
    public SerginDetailPanelContext Context { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IDialogService DialogService { get; set; } = default!;

    [Inject]
    private IScopeAuthorization ScopeAuthorization { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private IReadOnlyList<GatewayMeterItem> Meters { get; set; } = [];

    private string Title => Localizer.Text(DeviceUiTexts.GatewayMetersTitle, new { Count = Formatter.Number(Meters.Count) });

    private string InOtherScopesText => inOtherScopes == 1
        ? Localizer.Text(DeviceUiTexts.OneMeterInOtherScopes)
        : Localizer.Text(DeviceUiTexts.MetersInOtherScopes, new { Count = Formatter.Number(inOtherScopes) });

    protected override async Task OnParametersSetAsync()
    {
        if (loadedFor == (Context.RecordId, Context.Generation))
        {
            return;
        }

        loadedFor = (Context.RecordId, Context.Generation);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        DeviceIntenralId id = new(Context.RecordId);
        ErrorOr<DeviceQueryResponse> device = await Dispatcher.SendAsync(new GetDeviceByIdQueryCommand(id));

        if (device.IsError)
        {
            Fail(device.FirstError);
            return;
        }

        if (device.Value.Kind != DeviceKind.Gateway)
        {
            state = PanelState.Hidden;
            return;
        }

        ErrorOr<GatewayMetersResponse> meters = await Dispatcher.SendAsync(new GetGatewayMetersQueryCommand(id));

        if (meters.IsError)
        {
            Fail(meters.FirstError);
            return;
        }

        gateway = device.Value;
        Meters = meters.Value.Meters;
        inOtherScopes = meters.Value.InOtherScopes;
        canUpdate = await ScopeAuthorization.CurrentUserHasAsync(DevicePermissions.Update);
        state = PanelState.Loaded;
    }

    // A caller without the read right, or a device that does not exist, gets no panel.
    private void Fail(Error error)
    {
        Meters = [];
        inOtherScopes = 0;

        if (error.Type is ErrorType.Forbidden or ErrorType.NotFound)
        {
            state = PanelState.Hidden;
            return;
        }

        problem = ErrorPresenter.Present(error);
        state = PanelState.Failed;
    }

    private Task RegisterAsync() => gateway is null
        ? Task.CompletedTask
        : WhileBusyAsync(() => DialogService.ShowRegisterMetersAsync(Localizer, gateway));

    private Task UnregisterAsync(GatewayMeterItem meter) =>
        WhileBusyAsync(() => DialogService.ShowUnregisterMeterAsync(Localizer, meter.Id, meter.DeviceId, RowVersion.Create(meter.Version)));

    // The busy flag holds from the click to the reload, so a double click opens one dialog and no action uses a stale row.
    private async Task WhileBusyAsync(Func<Task> showDialog)
    {
        if (busy)
        {
            return;
        }

        busy = true;

        try
        {
            await showDialog();
            await LoadAsync();
        }
        finally
        {
            busy = false;
        }
    }
}
