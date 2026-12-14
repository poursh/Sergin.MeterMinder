using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.CosemRequests;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Application.Tasks.Queries;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The COSEM commands page of one DeviceManagement device (the route's id is DM's, so DM links here knowing no Connector id).
/// It loads <see cref="GetCosemPageQueryCommand"/> (not found for a device out of the caller's reach) and, for a device with
/// a live profile, offers the standard's objects as a tree and the selected object's attribute and method rows (reads always,
/// curated sets and actions with <c>permission.cn.devices.cosem-write</c>, any other with <c>permission.cn.devices.cosem-free-form</c>,
/// which also shows the "Any object" link); a Generic device without free-form says it has no guided commands. Send asks first where the form says so, starts the
/// task on the profile and follows its run: the card shows "Queued" until the run writes its row, or until the run's item
/// ends without writing one (refused when it ran), when the card shows why. The page re-reads the requests on the result
/// signal and every 2 seconds while the current request is unfinished; both stop when it is disposed. Read, write and
/// free-form rights are all held on the current scope: the page's query checks read there, so the forms follow the same rule.
/// The header's connection is <see cref="CosemOnline"/>'s.
/// The signal's callback runs on the listener's thread, so it only posts a re-read to the circuit. ConcurrencyContext is never
/// read here: DM's GetOne, run by the COSEM validators, leaves DM's version in it.
/// </summary>
public sealed partial class CosemPage : IAsyncDisposable
{
    private const int PageSize = 50;

    // The Connector's schema, where its task runs live (ConnectorDbContext.Schema, which Presentation cannot reference).
    private const string Schema = "cn";

    private static readonly TimeSpan pollInterval = TimeSpan.FromSeconds(2);

    private CosemPageResponse? header;
    private SerginProblem? problem;
    private Guid? loadedDevice;
    private bool canWrite;
    private bool canFreeForm;
    private bool busy;
    private string? sendingKey;
    private string? loadedObis;
    private IReadOnlyList<CosemAttributeValue> values = [];
    private Guid? runId;
    private Guid? opened;
    private bool queued;
    private CosemRequestItem? current;
    private CosemRequestItem? latestFinished;
    private string? runFailure;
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

    /// <summary>The OBIS code of the selected object (the <c>obis</c> query parameter); the first listed object when absent or unknown.</summary>
    [SupplyParameterFromQuery(Name = "obis")]
    public string? Obis { get; set; }

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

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
    private IDateTimeProvider Clock { get; set; } = default!;

    [Inject]
    private ILogger<CosemPage> Logger { get; set; } = default!;

    /// <summary>Whether the current request is still waiting for its row or for the meter.</summary>
    internal bool Unfinished => queued || current is { Status: CosemRequestStatus.Pending or CosemRequestStatus.Claimed };

    private IReadOnlyList<SerginBreadcrumb> Trail =>
    [
        SerginBreadcrumb.Data(header?.DeviceIdText ?? DeviceId.ToString(), $"/dm/devices/{DeviceId}"),
        new(CosemUiTexts.Title),
    ];

    // The objects the device standard lists, the tree's content; none for a standard that lists none (Generic).
    private IReadOnlyList<CosemObjectDefinition> Objects =>
        header?.Standard is { } standard ? DeviceStandards.Get(standard).Objects.Objects : [];

    private CosemCatalog? Catalog => header?.Standard is { } standard ? DeviceStandards.Get(standard).Catalog : null;

    // Reads are always allowed here (the page's query checked the read right); sets and actions follow the other two.
    private CosemRights Rights => new(true, canWrite, canFreeForm);

    // The object the query's obis names, else the first one listed.
    private CosemObjectDefinition? Selected
    {
        get
        {
            if (Obis is { Length: > 0 } code && header?.Standard is { } standard
                && DeviceStandards.Get(standard).Objects.Find(code) is { } named)
            {
                return named;
            }

            return Objects.Count > 0 ? Objects[0] : null;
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

    private string? ConnectionText => header?.ProfileId is null
        ? null
        : CosemOnline.Derive(header.LastReadAtUtc, latestFinished, Clock.UtcNow) switch
        {
            CosemConnection.Online => Localizer.Text(CosemUiTexts.Online),
            CosemConnection.Offline => Localizer.Text(CosemUiTexts.Offline),
            _ => null,
        };

    private string? LastReadText => header?.LastReadAtUtc is { } utc
        ? Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone)
        : null;

    protected override async Task OnParametersSetAsync()
    {
        if (loadedDevice == DeviceId)
        {
            // Another object was selected: its latest values are read.
            if (Selected?.Obis != loadedObis)
            {
                await LoadValuesAsync();
            }

            return;
        }

        loadedDevice = DeviceId;
        runId = null;
        opened = null;
        queued = false;
        current = null;
        latestFinished = null;
        runFailure = null;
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

        // Busy before the confirm: a second click while the first one's dialog is open sends nothing.
        busy = true;

        try
        {
            if (send.Confirm is { } confirm && !await ConfirmAsync(confirm))
            {
                return;
            }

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
            runFailure = null;
            queued = true;
        }
        finally
        {
            busy = false;
        }

        await RefreshAsync(quietly: false);
    }

    /// <summary>Sends what a row asked for: the editor already confirmed it, so no dialog asks again.</summary>
    internal async Task SendRowAsync(CosemRowSend row)
    {
        ArgumentNullException.ThrowIfNull(row);

        // The first request is still under way (its button spins): a second click sends nothing.
        if (busy || Unfinished)
        {
            return;
        }

        sendingKey = row.Command.Key;
        await SendAsync(new CosemSend(Template(row), null));

        // A send that did not start (busy, refused) leaves nothing to follow.
        if (!Unfinished)
        {
            sendingKey = null;
        }
    }

    // The task command of a row, on the page's profile (the send fills in its id).
    private static ITaskCommand Template(CosemRowSend row)
    {
        var target = new DeviceProfileId(Guid.Empty);
        CosemRowCommand command = row.Command;
        CosemObjectDefinition obj = row.CosemObject;

        return command.Sends switch
        {
            CosemSendKind.Read => new ReadCosemAttributeCommand(target, obj.ClassId, obj.Obis, command.Index),
            CosemSendKind.Write => new WriteCosemObjectCommand(
                target, command.CatalogEntry!, row.Clock, command.ValueKind == CosemValueKind.TypedValue ? row.Value : null),
            _ => new SendCosemRequestCommand(target, command.Operation, obj.ClassId, obj.Obis, command.Index, FreeFormValue(row)),
        };
    }

    // A free-form Set sends the element the editor built; an Action sends integer 0, or nothing when it takes none.
    private static string? FreeFormValue(CosemRowSend row)
    {
        if (row.Command.ValueKind == CosemValueKind.ActionZero)
        {
            return CosemData.Integer(0);
        }

        return row.Command.Operation == CosemOperation.Get ? null : row.Value;
    }

    private void SelectObject(CosemObjectDefinition item) =>
        Navigation.NavigateTo(Navigation.GetUriWithQueryParameter("obis", item.Obis));

    private async Task OpenFreeFormAsync()
    {
        IDialogReference dialog = await Dialogs.ShowAsync<CosemFreeFormDialog>(
            Localizer.Text(CosemUiTexts.FreeForm),
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true });

        DialogResult? result = await dialog.Result;
        if (result is { Canceled: false, Data: CosemSend send } && !busy && !Unfinished)
        {
            await SendAsync(send);
        }
    }

    // A large value in a message box: the XML as stored.
    private async Task ViewAsync(CosemValueView view) =>
        await Dialogs.ShowMessageBoxAsync(Localizer.Text(CosemUiTexts.View), view.RawXml);

    private async Task LoadValuesAsync()
    {
        CosemObjectDefinition? selected = Selected;
        loadedObis = selected?.Obis;

        if (selected is null || header?.ProfileId is not { } profileId)
        {
            values = [];
            return;
        }

        ErrorOr<CosemObjectValuesResponse> read =
            await Dispatcher.SendAsync(new GetCosemObjectValuesQueryCommand(profileId, selected.Obis));
        values = read.IsError ? [] : read.Value.Values;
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

        // On the current scope, where the page's query checked the read right: one rule for every right the page shows.
        canWrite = await Authorization.CurrentUserHasAsync(DeviceProfilePermissions.CosemWrite);
        canFreeForm = await Authorization.CurrentUserHasAsync(DeviceProfilePermissions.CosemFreeForm);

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
        latestFinished = result.Value.LatestFinished;
        await LoadValuesAsync();

        if (runFailure is not null)
        {
            // The run ended without a request: the card keeps saying why until the next send, open or reload.
            return;
        }

        current = runId is null && opened is { } id
            ? history.FirstOrDefault(item => item.Id == id) ?? current
            : result.Value.Current;
        queued = runId is not null && current is null;

        if (queued && runId is { } run)
        {
            await FollowRunAsync(profileId, run);
        }

        if (!Unfinished)
        {
            sendingKey = null;
        }
    }

    // Still no request for the run: once its item is final it will write none, so "Queued" ends (and with it the poll) and
    // the card says why. The item may have written its row just after the requests were read, so they are read once more.
    private async Task FollowRunAsync(DeviceProfileId profileId, Guid run)
    {
        ErrorOr<IReadOnlyCollection<TaskRunItemListItem>> items = await Dispatcher.SendAsync(new GetTaskRunItemsQuery(Schema, run));
        if (items.IsError || CosemRunItems.Finished(items.Value) is not { } item)
        {
            return;
        }

        ErrorOr<CosemRequestsResponse> again =
            await Dispatcher.SendAsync(new GetCosemRequestsQueryCommand(profileId, run, historyPage, PageSize));
        if (!again.IsError && again.Value.Current is { } written)
        {
            history = again.Value.Items;
            total = again.Value.TotalCount;
            latestFinished = again.Value.LatestFinished;
            current = written;
            queued = false;
            return;
        }

        queued = false;
        runFailure = CosemRequestText.RunItemFailure(Localizer, item.ErrorCode, item.ErrorDescription);
    }

    private void Open(CosemRequestItem item)
    {
        runId = null;
        queued = false;
        runFailure = null;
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
        // A signal or tick already on its way when the page went: its renderer is gone, so nothing is posted.
        if (disposed)
        {
            return;
        }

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
