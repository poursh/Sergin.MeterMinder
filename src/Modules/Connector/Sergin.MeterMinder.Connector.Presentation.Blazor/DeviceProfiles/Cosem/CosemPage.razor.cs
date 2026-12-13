using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.CosemRequests;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The COSEM commands page of one DeviceManagement device (the route's id is DM's, so DM links here knowing no Connector id).
/// It loads <see cref="GetCosemPageQueryCommand"/> (not found for a device out of the caller's reach) and, for a device with
/// a live profile, offers the Guided tab (the standard's catalog: reads always, sets and actions with
/// <c>permission.cn.devices.cosem-write</c>) and the Free-form tab (only with <c>permission.cn.devices.cosem-free-form</c>);
/// a Generic device without free-form says it has no guided commands. Send asks first where the form says so, starts the
/// task on the profile and follows its run: the card shows "Queued" until the run writes its row. The page re-reads the
/// requests on the result signal and every 2 seconds while the current request is unfinished; both stop when it is disposed.
/// The signal's callback runs on the listener's thread, so it only posts a re-read to the circuit. ConcurrencyContext is never
/// read here: DM's GetOne, run by the COSEM validators, leaves DM's version in it.
/// </summary>
public sealed partial class CosemPage : IAsyncDisposable
{
    private const int PageSize = 50;

    private static readonly TimeSpan pollInterval = TimeSpan.FromSeconds(2);

    private CosemPageResponse? header;
    private SerginProblem? problem;
    private Guid? loadedDevice;
    private bool canWrite;
    private bool canFreeForm;
    private bool busy;
    private Guid? runId;
    private Guid? opened;
    private bool queued;
    private CosemRequestItem? current;
    private IReadOnlyList<CosemRequestItem> history = [];
    private int total;
    private int historyPage = 1;
    private TimeZoneInfo timeZone = TimeZoneInfo.Utc;
    private IDisposable? subscription;
    private PeriodicTimer? poller;
    private volatile bool disposed;

    /// <summary>The DeviceManagement device's id.</summary>
    [Parameter]
    public Guid DeviceId { get; set; }

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IScopeAuthorization Authorization { get; set; } = default!;

    [Inject]
    private ICosemResultSignal Signal { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private IUiTimeZoneStore TimeZones { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ILogger<CosemPage> Logger { get; set; } = default!;

    /// <summary>Whether the current request is still waiting for its row or for the meter.</summary>
    internal bool Unfinished => queued || current is { Status: CosemRequestStatus.Pending or CosemRequestStatus.Claimed };

    private IReadOnlyList<SerginBreadcrumb> Trail =>
    [
        SerginBreadcrumb.Data(header?.DeviceIdText ?? DeviceId.ToString(), $"/dm/devices/{DeviceId}"),
        new(CosemUiTexts.Title),
    ];

    // The catalog's entries the person may send: reads with the page's read right, sets and actions with the write right.
    private IReadOnlyList<CosemCatalogEntry> GuidedEntries
    {
        get
        {
            if (header?.Standard is not { } standard)
            {
                return [];
            }

            CosemCatalog catalog = DeviceStandards.Get(standard).Catalog;

            return
            [
                .. header.CatalogKeys
                    .Select(catalog.Find)
                    .OfType<CosemCatalogEntry>()
                    .Where(entry => entry.Operation == CosemOperation.Get || canWrite),
            ];
        }
    }

    private string? StandardText => header?.Standard is { } standard ? Localizer.Text(DeviceProfileTexts.StandardValues.For(standard)) : null;

    private string? StatusText => header?.Status switch
    {
        DeviceProfileStatus.Ready => Localizer.Text(DeviceProfileTexts.Ready),
        DeviceProfileStatus.Pending when header.PendingReason is { } reason =>
            Localizer.Text(DeviceProfileTexts.Pending) + " · " + Localizer.Text(DeviceProfileTexts.PendingReasonValues.For(reason)),
        DeviceProfileStatus.Pending => Localizer.Text(DeviceProfileTexts.Pending),
        _ => null,
    };

    private string? LastReadText => header?.LastReadAtUtc is { } utc
        ? Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone)
        : null;

    protected override async Task OnParametersSetAsync()
    {
        if (loadedDevice == DeviceId)
        {
            return;
        }

        loadedDevice = DeviceId;
        runId = null;
        opened = null;
        queued = false;
        current = null;
        history = [];
        total = 0;
        historyPage = 1;

        await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Not during prerender: a prerendered page is never disposed by a circuit, so it must hold nothing, and the viewer's
        // time zone is asked of the browser, which only answers once the circuit is up (times show in UTC until then).
        if (firstRender && !disposed)
        {
            subscription = Signal.Subscribe(OnResult);
            poller = new PeriodicTimer(pollInterval);
            _ = PollAsync(poller);

            timeZone = await TimeZones.GetTimeZoneAsync();
            StateHasChanged();
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        disposed = true;
        subscription?.Dispose();
        subscription = null;
        poller?.Dispose();
        poller = null;

        return ValueTask.CompletedTask;
    }

    /// <summary>Sends what a form asks for, after the person confirms where it must; the card then follows the new run.</summary>
    internal async Task SendAsync(CosemSend send)
    {
        ArgumentNullException.ThrowIfNull(send);

        if (busy || header?.ProfileId is not { } profileId)
        {
            return;
        }

        if (send.Confirm is { } confirm && !await ConfirmAsync(confirm))
        {
            return;
        }

        busy = true;

        try
        {
            ErrorOr<TaskRunStartedResponse> started =
                await Dispatcher.StartTaskAsync(send.Template, [new TaskTarget(profileId.Value)]);

            if (started.IsError)
            {
                ErrorPresenter.Notify(started.Errors);
                return;
            }

            runId = started.Value.Run.RunId;
            opened = null;
            current = null;
            queued = true;
        }
        finally
        {
            busy = false;
        }

        await RefreshAsync(quietly: false);
    }

    private async Task LoadAsync()
    {
        ErrorOr<CosemPageResponse> loaded = await Dispatcher.SendAsync(new GetCosemPageQueryCommand(DeviceId));
        if (loaded.IsError)
        {
            header = null;
            problem = ErrorPresenter.Present(loaded.FirstError);
            return;
        }

        problem = null;
        header = loaded.Value;

        // Profiles are global, so the page's rights are held on any scope, as the tasks check them.
        canWrite = await Authorization.CurrentUserHoldsAnywhereAsync(DeviceProfilePermissions.CosemWrite);
        canFreeForm = await Authorization.CurrentUserHoldsAnywhereAsync(DeviceProfilePermissions.CosemFreeForm);

        await RefreshAsync(quietly: false);
    }

    private Task ReloadAsync()
    {
        loadedDevice = null;
        return OnParametersSetAsync();
    }

    // Reads the requests again: the history page, and the card's request (the run's, else the opened row, else the newest).
    private async Task RefreshAsync(bool quietly)
    {
        if (disposed || header?.ProfileId is not { } profileId)
        {
            return;
        }

        ErrorOr<CosemRequestsResponse> result =
            await Dispatcher.SendAsync(new GetCosemRequestsQueryCommand(profileId, runId, historyPage, PageSize));

        if (result.IsError)
        {
            if (!quietly)
            {
                ErrorPresenter.Notify(result.FirstError);
            }

            return;
        }

        history = result.Value.Items;
        total = result.Value.TotalCount;

        current = runId is null && opened is { } id
            ? history.FirstOrDefault(item => item.Id == id) ?? current
            : result.Value.Current;
        queued = runId is not null && current is null;
    }

    private void Open(CosemRequestItem item)
    {
        runId = null;
        queued = false;
        opened = item.Id;
        current = item;
    }

    private async Task ChangePageAsync(int selected)
    {
        historyPage = selected;
        await RefreshAsync(quietly: false);
    }

    private async Task<bool> ConfirmAsync(string message)
    {
        bool? confirmed = await Dialogs.ShowMessageBoxAsync(
            Localizer.Text(CosemUiTexts.SendTitle),
            message,
            yesText: Localizer.Text(CosemUiTexts.Send),
            cancelText: Localizer.Text(CommonTexts.Cancel));

        return confirmed == true;
    }

    // On the listener's thread: no waiting here, only a re-read posted to the circuit, and only when it may concern this page.
    private void OnResult(Guid id)
    {
        if (!disposed && (queued || current?.Id == id))
        {
            _ = RefreshFromOutsideAsync();
        }
    }

    private async Task PollAsync(PeriodicTimer timer)
    {
        try
        {
            while (!disposed && await timer.WaitForNextTickAsync())
            {
                if (Unfinished)
                {
                    await RefreshFromOutsideAsync();
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // Disposed between ticks.
        }
    }

    private async Task RefreshFromOutsideAsync()
    {
        try
        {
            await InvokeAsync(async () =>
            {
                await RefreshAsync(quietly: true);
                StateHasChanged();
            });
        }
        catch (Exception exception)
        {
            // Nothing awaits a tick or a signal: a failed re-read is logged, and the next tick tries again.
            LogRefreshFailed(Logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The COSEM commands page could not read its requests again.")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);
}
