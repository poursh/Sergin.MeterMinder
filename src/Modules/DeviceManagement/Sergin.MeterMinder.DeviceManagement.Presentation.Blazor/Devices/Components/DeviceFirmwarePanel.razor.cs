using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// The Firmware panel on a device's page (panel key <c>dm.device</c>): the expected firmware with its release date, the
/// reported firmware with the time it last changed, and the firmware state as a chip. The device is read again, with its version,
/// when the page's generation moves and after the Set expected firmware dialog closes, so the next write is sent at the
/// version just read. The action shows to a reader who may update the device on its scope.
/// </summary>
public sealed partial class DeviceFirmwarePanel
{
    private PanelState state = PanelState.Loading;
    private SerginProblem? problem;
    private (Guid RecordId, int Generation)? loadedFor;
    private bool canUpdate;
    private bool busy;
    private TimeZoneInfo timeZone = TimeZoneInfo.Utc;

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
    private IUiTimeZoneStore TimeZones { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    /// <summary>The version of the device as last read: what a write sent from here is checked against.</summary>
    internal RowVersion? LoadedVersion { get; private set; }

    private DeviceQueryResponse? Record { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (loadedFor == (Context.RecordId, Context.Generation))
        {
            return;
        }

        loadedFor = (Context.RecordId, Context.Generation);
        await LoadAsync();
    }

    // The browser's zone is asked after the first render: JS interop is not available while prerendering, where the time shows in
    // the app-wide default zone (as on the Connector's strip).
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            timeZone = await TimeZones.GetTimeZoneAsync();

            if (Record?.ReportedFirmwareAtUtc is not null)
            {
                StateHasChanged();
            }
        }
    }

    private async Task LoadAsync()
    {
        ErrorOr<Versioned<DeviceQueryResponse>> result =
            await Dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(Context.RecordId)));

        if (result.IsError)
        {
            Record = null;
            LoadedVersion = null;
            state = StateOf(result.FirstError);

            return;
        }

        Record = result.Value.Value;
        LoadedVersion = result.Value.Version;
        canUpdate = await ScopeAuthorization.CurrentUserHasAsync(DevicePermissions.Update);
        state = PanelState.Loaded;
    }

    // An error's own description is plain English and never shown. A caller without the read right, or a device that does not
    // exist, gets no panel.
    private PanelState StateOf(Error error)
    {
        if (error.Type is ErrorType.Forbidden or ErrorType.NotFound)
        {
            return PanelState.Hidden;
        }

        problem = ErrorPresenter.Present(error);

        return PanelState.Failed;
    }

    private async Task ReloadAsync()
    {
        await LoadAsync();
        StateHasChanged();
    }

    private string ExpectedText(DeviceQueryResponse device)
    {
        if (device.ExpectedFirmwareVersion is not { } version)
        {
            return Localizer.Text(DeviceUiTexts.ExpectedNotSet);
        }

        return device.ExpectedFirmwareReleaseDate is { } date
            ? $"{version} · {Localizer.Text(DeviceUiTexts.ReleasedOn, new { Date = Formatter.Date(AtMidnightUtc(date), TimeZoneInfo.Utc) })}"
            : version;
    }

    private string ReportedText(DeviceQueryResponse device)
    {
        if (device.ReportedFirmware is not { } reported)
        {
            return Localizer.Text(DeviceUiTexts.NotReported);
        }

        // DeviceManagement hears the firmware only when it changes, so this time is when it last changed, not when it was last read.
        return device.ReportedFirmwareAtUtc is { } at
            ? Localizer.Text(
                DeviceUiTexts.ReportedSince,
                new { Reported = reported, When = Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)), timeZone) })
            : reported;
    }

    private static DateTimeOffset AtMidnightUtc(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    // The busy flag holds from the click to the reload, so a double click opens one dialog.
    private async Task SetExpectedAsync()
    {
        if (busy || Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            DialogParameters<SetExpectedFirmwareDialog> parameters = new()
            {
                { dialog => dialog.Device, Record },
                { dialog => dialog.DeviceVersion, LoadedVersion },
            };

            IDialogReference dialog = await DialogService.ShowAsync<SetExpectedFirmwareDialog>(
                Localizer.Text(DeviceUiTexts.SetExpectedFirmware),
                parameters,
                new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

            await dialog.Result;
        }
        finally
        {
            busy = false;
        }

        // Reload however the dialog closed: the next open must send the version just read.
        await ReloadAsync();
    }
}
