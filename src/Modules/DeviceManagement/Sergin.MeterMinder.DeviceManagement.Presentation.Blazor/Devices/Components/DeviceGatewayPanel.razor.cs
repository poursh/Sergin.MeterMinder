using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// The Gateway/DCU panel on a meter's page (panel key <c>dm.device</c>); a gateway's page gets no panel. A gateway out of the
/// reader's reach, or deleted, has an id but no device id text: the panel then says so without a link, and still offers
/// Unregister. The device is read again, with its version, when the page's generation moves and after a dialog closes,
/// however it closed.
/// </summary>
public sealed partial class DeviceGatewayPanel
{
    private PanelState state = PanelState.Loading;
    private SerginProblem? problem;
    private (Guid RecordId, int Generation)? loadedFor;
    private DeviceQueryResponse? meter;
    private RowVersion? version;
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
    private IStringLocalizer Localizer { get; set; } = default!;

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
        ErrorOr<Versioned<DeviceQueryResponse>> result =
            await Dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(Context.RecordId)));

        if (result.IsError)
        {
            meter = null;
            version = null;
            state = StateOf(result.FirstError);
            return;
        }

        meter = result.Value.Value;
        version = result.Value.Version;

        if (meter.Kind != DeviceKind.Meter)
        {
            state = PanelState.Hidden;
            return;
        }

        canUpdate = await ScopeAuthorization.CurrentUserHasAsync(DevicePermissions.Update);
        state = PanelState.Loaded;
    }

    // A caller without the read right, or a device that does not exist, gets no panel.
    private PanelState StateOf(Error error)
    {
        if (error.Type is ErrorType.Forbidden or ErrorType.NotFound)
        {
            return PanelState.Hidden;
        }

        problem = ErrorPresenter.Present(error);

        return PanelState.Failed;
    }

    private Task RegisterAsync() => meter is null
        ? Task.CompletedTask
        : WhileBusyAsync(() => DialogService.ShowRegisterMetersAsync(Localizer, meter));

    private Task UnregisterAsync() => meter is null || version is null
        ? Task.CompletedTask
        : WhileBusyAsync(() => DialogService.ShowUnregisterMeterAsync(Localizer, meter.Id, meter.DeviceId, version));

    // The busy flag holds from the click to the reload, so a double click opens one dialog and no action uses a stale version.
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
