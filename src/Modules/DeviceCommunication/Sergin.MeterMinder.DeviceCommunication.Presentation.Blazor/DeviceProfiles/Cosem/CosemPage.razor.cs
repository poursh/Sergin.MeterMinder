using System.Globalization;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceStandards;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Promote;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Application.Tasks.Queries;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.Modules;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The COSEM commands page of one DeviceManagement device (the route's id is DM's, so DM links here knowing no Connector id).
/// It loads <see cref="GetCosemPageQueryCommand"/> (not found for a device out of the caller's reach) and, for a device with
/// a live profile, offers the standard's objects as a tree and the selected object's attribute and method rows (reads always,
/// curated sets and actions with <c>permission.dc.devices.cosem-write</c>, any other with <c>permission.dc.devices.cosem-free-form</c>,
/// which also shows the "Any object" link); a Generic device without free-form says it has no guided commands. Send asks first where the form says so, starts the
/// task on the profile and follows its run: the sending button spins until the run's request is final (a run whose item
/// ends without writing a request is refused: the page says why). "Get scaled" and "Get all" are sequences of such runs under
/// one key, so the button keeps spinning between their steps. "Last rows" is such a sequence too: it reads the profile's
/// entries_in_use, then the newest rows up to it, a step worked out only once the first has ended. "By date" is one read.
/// The history lists the requests, each with its result in a dialog.
/// The page re-reads the requests on the result
/// signal and every 2 seconds while the current request is unfinished; both stop when it is disposed. Read, write and
/// free-form rights are all held on the current scope: the page's query checks read there, so the forms follow the same rule.
/// The header's connection is the live <see cref="DevicePresenceSign"/>, read again every 15 seconds on a poll of its own. It
/// needs the profile's read right, which the page does not: without it the page shows no sign.
/// The tree is <see cref="CosemTreeSource"/>'s: the meter's stored object list when there is one, else the standard's.
/// Discover (the header's button, or the object_list row's "Refresh tree") runs the task that stores a new list; the page
/// reads the list again once it sees a newer succeeded Get of the object_list.
/// The signal's callback runs on the listener's thread, in the context the page subscribed in, so the circuit's culture holds;
/// it only posts a re-read to the circuit. ConcurrencyContext is never read here: DM's GetOne, run by the COSEM validators,
/// leaves DM's version in it.
/// </summary>
public sealed partial class CosemPage : IAsyncDisposable
{
    // The header's Discover button and its spinner.
    private const string DiscoverKey = CosemDiscoverButton.Key;

    // The Connector's schema, where its task runs live (DeviceCommunicationDbContext.Schema, which Presentation cannot reference).
    private const string Schema = "dc";

    // A profile generic's entries_in_use (class 7): how many rows its buffer holds.
    private const byte EntriesInUseIndex = 7;

    // The disconnect control: its remote_reconnect method and its control_state attribute.
    private const ushort DisconnectClass = 70;
    private const byte RemoteReconnectIndex = 2;
    private const byte ControlStateIndex = 3;

    private static readonly TimeSpan pollInterval = TimeSpan.FromSeconds(2);

    private CosemPageResponse? header;
    private CosemTreeSource source = CosemTreeSource.Standard(CosemObjectList.Empty);

    // The object_list request whose stored list the tree has read: a later one reads it again.
    private Guid? objectListLoadedFor;
    private SerginProblem? problem;
    private Guid? loadedDevice;
    private bool canWrite;
    private bool canFreeForm;

    // The firmware the device expects against what the meter listed; null until the stored list has been read.
    private FirmwareComparisonView? firmware;

    // How many objects the meter's stored list holds: what a promotion would store.
    private int discoveredCount;
    private bool CanPromote { get; set; }
    private bool promoting;
    private bool busy;
    private string? sendingKey;

    // The object the sending key belongs to: another class may have a row of the same key under the same OBIS code.
    private (ushort ClassId, string Obis)? sendingObject;

    // The object whose latest values are shown.
    private (ushort ClassId, string Obis)? loadedObject;
    private IReadOnlyList<CosemAttributeValue> values = [];
    private Guid? runId;
    private bool sequence;
    private TaskCompletionSource<bool>? runEnd;

    // Counts the runs (and the device switches): a re-read that began under an older count is stale and writes only the history.
    private int runGeneration;
    private bool queued;
    private CosemRequestItem? current;
    private CosemRequestItem? latestFinished;
    private string? runFailure;
    private IReadOnlyList<CosemRequestItem> history = [];
    private int total;
    private int historyPage = 1;
    private int historyPageSize = CosemHistory.DefaultPageSize;
    private TimeZoneInfo timeZone = TimeZoneInfo.Utc;
    private IDisposable? subscription;
    private PeriodicTimer? poller;
    private PeriodicTimer? presencePoller;

    // The last answer and the device it is about, so that it is never shown for another one.
    private (Guid Device, DevicePresenceQueryResponse? State)? presence;

    // Counts the presence reads: an answer that a later read overtook is dropped.
    private int presenceReads;
    private volatile bool disposed;

    /// <summary>The DeviceManagement device's id.</summary>
    [Parameter]
    public Guid DeviceId { get; set; }

    /// <summary>The OBIS code of the selected object (the <c>obis</c> query parameter); the first listed object when absent or unknown.</summary>
    [SupplyParameterFromQuery(Name = "obis")]
    public string? Obis { get; set; }

    /// <summary>The class of the selected object (the <c>class</c> query parameter), where two share a code; the first listed when absent or unknown.</summary>
    [SupplyParameterFromQuery(Name = "class")]
    public string? ObjectClass { get; set; }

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
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IUiTimeZoneStore TimeZones { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private DeviceStandardRegistry Standards { get; set; } = default!;

    [Inject]
    private TextCatalog Texts { get; set; } = default!;

    [Inject]
    private ICosemValueProtector Protector { get; set; } = default!;

    [Inject]
    private ILogger<CosemPage> Logger { get; set; } = default!;

    [Inject]
    private SerginUiModuleCatalog Modules { get; set; } = default!;

    /// <summary>Whether the current request is still waiting for its row or for the meter.</summary>
    internal bool Unfinished => queued || current is { Status: CosemRequestStatus.Pending or CosemRequestStatus.Claimed };

    // A request, or a sequence of them, is under way: no other command may be sent.
    private bool Working => busy || sequence || promoting || Unfinished;

    private const string DevicesPath = "/dm/devices";

    private bool Discovering => sendingKey == DiscoverKey;

    // The device's own trail (its list, then the device), as the device page shows it, then this page. The list step
    // comes from DeviceManagement's drawer entry, found by its path: this module does not reference that one.
    private IReadOnlyList<SerginBreadcrumb> Trail =>
    [
        .. Modules.NavItems.Where(item => string.Equals(item.Href, DevicesPath, StringComparison.OrdinalIgnoreCase)).Take(1).Select(SerginBreadcrumb.Of),
        SerginBreadcrumb.Data(header?.DeviceIdText ?? DeviceId.ToString(), $"{DevicesPath}/{DeviceId}"),
        new(CosemUiTexts.Title),
    ];

    // The tree's content: the meter's stored object list, else the standard's (none for Generic).
    private IReadOnlyList<CosemObjectDefinition> Objects => source.Objects;

    private CosemCatalog? Catalog => header is { Standard: { } standard } shown ? Standards.CatalogOf(standard, shown.Kind) : null;

    private CosemNames Names => new(Texts, header?.Standard is { } standard ? Standards.Get(standard) : null);

    // A gateway's own requests take one of its slots too, so they wait for it as its meters' do.
    private bool ThroughGateway => header is { BehindGateway: true } or { Kind: DeviceKind.Gateway };

    // Reads are always allowed here (the page's query checked the read right); sets and actions follow the other two.
    private CosemRights Rights => new(true, canWrite, canFreeForm);

    // The object the query's obis (and class) names, else the first one listed.
    private CosemObjectDefinition? Selected
    {
        get
        {
            if (Obis is { Length: > 0 } code)
            {
                ushort? classId = ushort.TryParse(ObjectClass, NumberStyles.None, CultureInfo.InvariantCulture, out ushort parsed) ? parsed : null;
                if ((source.Find(code, classId) ?? source.Find(code)) is { } named)
                {
                    return named;
                }
            }

            return Objects.Count > 0 ? Objects[0] : null;
        }
    }

    // Where the tree's objects come from: the meter's list and when it was read, else the firmware's list, else the standard's;
    // none for an empty tree.
    private string? Caption
    {
        get
        {
            if (source.ReadAtUtc is { } readAt)
            {
                return Localizer.Text(CosemUiTexts.FromMeter, new { ReadAt = Time(readAt) });
            }

            if (source.FirmwareVersion is { } version)
            {
                return Localizer.Text(CosemUiTexts.FromFirmware, new { Version = version });
            }

            return Objects.Count > 0 && StandardText is { } standard ? Localizer.Text(CosemUiTexts.StandardList, new { Standard = standard }) : null;
        }
    }

    // The button that makes the meter's objects the firmware's list: only for a person who may read the list's version and edit it.
    private bool PromoteShown => CanPromote && header?.ProfileId is not null && firmware is not null;

    private string? PromoteText
    {
        get
        {
            if (!PromoteShown || firmware is null)
            {
                return null;
            }

            return firmware.Version is { } version
                ? Localizer.Text(CosemUiTexts.PromoteButton, new { Version = version })
                : Localizer.Text(CosemUiTexts.PromoteButtonUnnamed);
        }
    }

    // The reason shown under the disabled button; the server's own text for the last one names no version.
    private string? PromoteReason
    {
        get
        {
            if (!PromoteShown || firmware is null)
            {
                return null;
            }

            return firmware.PromoteBlock switch
            {
                PromoteBlock.NoExpectedFirmware => Localizer.Text(CosemUiTexts.PromoteNoExpected),
                PromoteBlock.FirmwareNotReported => Localizer.Text(CosemUiTexts.PromoteNotReported),
                PromoteBlock.FirmwareDiffers => Localizer.Text(
                    CosemUiTexts.PromoteDiffers, new { Reported = firmware.ReportedFirmware, Expected = firmware.Version }),
                PromoteBlock.NotDiscovered => Localizer.Text(CosemUiTexts.PromoteNotDiscovered),
                PromoteBlock.DiscoveredUnderOther => UnderOtherText(firmware.ReadFirmware),
                _ when firmware.Comparison.State == ObjectListState.Matches => Localizer.Text(CosemUiTexts.PromoteAlreadyMatches),
                _ => null,
            };
        }
    }

    private string UnderOtherText(string? read) =>
        read is null ? Localizer.Text(CosemUiTexts.PromoteUnderUnknown) : Localizer.Text(CosemUiTexts.PromoteUnderOther, new { Read = read });

    private string? StandardText => header?.Standard is { } standard ? Localizer.Text(Texts.NameOf(Standards.Get(standard))) : null;

    private string? StatusText => header?.Status switch
    {
        DeviceProfileStatus.Ready => Localizer.Text(DeviceProfileTexts.Ready),
        DeviceProfileStatus.Pending when header.PendingReason is { } reason =>
            Localizer.Text(DeviceProfileTexts.Pending) + " · " + Localizer.Text(DeviceProfileTexts.PendingReasonValues.For(reason)),
        DeviceProfileStatus.Pending => Localizer.Text(DeviceProfileTexts.Pending),
        _ => null,
    };

    private string? ConnectionText =>
        header?.ProfileId is not null && presence is { } read && read.Device == DeviceId && DevicePresenceSign.Of(read.State) is { } sign
            ? Localizer.Text(sign.Text)
            : null;

    private string? LastReadText => header?.LastReadAtUtc is { } utc
        ? Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone)
        : null;

    protected override async Task OnParametersSetAsync()
    {
        if (loadedDevice == DeviceId)
        {
            // Another object was selected: its latest values are read.
            if (IdentityOf(Selected) != loadedObject)
            {
                await LoadValuesAsync(quietly: false);
            }

            return;
        }

        loadedDevice = DeviceId;
        objectListLoadedFor = null;

        // A sequence of the previous device goes no further: its wait ends, and the generation makes any re-read under way stale.
        runGeneration++;
        runEnd?.TrySetResult(false);
        runId = null;
        queued = false;
        current = null;
        latestFinished = null;
        runFailure = null;
        firmware = null;
        discoveredCount = 0;
        history = [];
        total = 0;
        historyPage = 1;
        historyPageSize = CosemHistory.DefaultPageSize;

        await LoadAsync();
    }

    /// <summary>Re-reads the requests now, as a result signal or a poll tick does.</summary>
    internal Task RefreshNowAsync() => RefreshFromOutsideAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Not during prerender: a prerendered page is never disposed by a circuit, so it must hold nothing, and the viewer's
        // time zone is asked of the browser, which only answers once the circuit is up (times show in UTC until then).
        if (firstRender && !disposed)
        {
            subscription = Signal.Subscribe(OnResult);
            poller = new PeriodicTimer(pollInterval);
            _ = PollAsync(poller);
            presencePoller = new PeriodicTimer(DevicePresenceSign.PollInterval);
            _ = PollPresenceAsync(presencePoller);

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
        presencePoller?.Dispose();
        presencePoller = null;
        runEnd?.TrySetResult(false);

        return ValueTask.CompletedTask;
    }

    /// <summary>Sends what a form asks for, after the person confirms where it must, and follows the new run.</summary>
    internal async Task SendAsync(CosemSend send)
    {
        ArgumentNullException.ThrowIfNull(send);

        await StartRunAsync(send);
    }

    /// <summary>Sends what a row asked for: the editor already confirmed it, so no dialog asks again.</summary>
    internal async Task<bool> SendRowAsync(CosemRowSend row)
    {
        ArgumentNullException.ThrowIfNull(row);

        // The first request is still under way (its button spins): a second click sends nothing.
        if (Working)
        {
            return false;
        }

        CosemObjectDefinition obj = row.CosemObject;
        sendingKey = row.Command.Key;
        sendingObject = IdentityOf(obj);

        // The row's callback does not render this page for it: the spinner shows now and goes when the send ends.
        StateHasChanged();

        try
        {
            if (row.Command.Key == CosemRowCommands.ScaledKey(obj.Obis))
            {
                // The scaler first, so that the value read after it shows with its unit.
                ITaskCommand[] steps = [ReadAttribute(obj, 3), ReadAttribute(obj, row.Command.Index)];
                await SendSequenceAsync(obj, row.Command.Key, steps.ToAsyncEnumerable());
                return true;
            }

            if (row.Command.Sends == CosemSendKind.ReadLastRows)
            {
                await SendSequenceAsync(obj, row.Command.Key, LastRowsSteps(obj, row.Command.Index, row.Rows ?? CosemAccessSelection.DefaultLastRows));
                return true;
            }

            if (IsReconnect(row))
            {
                return await SendSequenceAsync(obj, row.Command.Key, ReconnectSteps(row));
            }

            bool started = await StartRunAsync(new CosemSend(Template(row), null));

            // A send that did not start (busy, refused) leaves nothing to follow.
            if (!Unfinished)
            {
                sendingKey = null;
            }

            return started;
        }
        finally
        {
            StateHasChanged();
        }
    }

    /// <summary>Reads every attribute of the selected object one after another, stopping at the first that fails.</summary>
    internal async Task GetAllAsync()
    {
        if (Working || Selected is not { } obj || Catalog is null)
        {
            return;
        }

        // The attributes that have a plain Get button: the one rule of the rows.
        ITaskCommand[] steps =
        [
            .. source.ClassFor(obj).Attributes
                .SelectMany(attribute => CosemRowCommands.ForAttribute(obj, attribute, Catalog, Rights, source.MeterAllowsRead(obj, attribute.Index)))
                .Where(command => command.Sends == CosemSendKind.Read && !command.Extra)
                .Select(command => ReadAttribute(obj, command.Index)),
        ];

        await SendSequenceAsync(obj, CosemRowCommands.AllKey(obj.Obis), steps.ToAsyncEnumerable());
    }

    /// <summary>Starts the Discover task: it reads the meter's association object_list, which the tree shows once stored.</summary>
    internal async Task DiscoverAsync()
    {
        if (Working)
        {
            return;
        }

        sendingKey = DiscoverKey;
        StateHasChanged();

        try
        {
            await StartRunAsync(new CosemSend(Discover(), null));

            // A send that did not start (busy, refused) leaves nothing to follow.
            if (!Unfinished)
            {
                sendingKey = null;
            }
        }
        finally
        {
            StateHasChanged();
        }
    }

    /// <summary>
    /// Makes the meter's stored objects the expected firmware's list. It reads the list's version and object count now and asks
    /// the person, so what is confirmed is what is replaced; the send then names that version, or creates the list when there is
    /// none. A list that changed (or appeared) since is never overwritten: the person is told, and the page reads it again.
    /// </summary>
    internal async Task PromoteAsync()
    {
        if (Working || header?.ProfileId is not { } profileId || firmware is not { FirmwareVersionId: { } firmwareId, Version: { } version, PromoteBlock: PromoteBlock.None }
            || firmware.Comparison.State == ObjectListState.Matches || source.ReadAtUtc is not { } readAt)
        {
            return;
        }

        Guid device = DeviceId;
        var reference = new FirmwareVersionReference(firmwareId);
        promoting = true;
        StateHasChanged();

        try
        {
            ErrorOr<Versioned<FirmwareObjectListResponse>> held = await Dispatcher.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(reference));
            if (held.IsError && held.FirstError.Type != ErrorType.NotFound)
            {
                ErrorPresenter.Notify(held.Errors);
                return;
            }

            string message = held.IsError
                ? Localizer.Text(CosemUiTexts.PromoteCreateConfirm, new { Version = version, New = discoveredCount, Device = header.DeviceIdText })
                : Localizer.Text(
                    CosemUiTexts.PromoteReplaceConfirm,
                    new { Old = held.Value.Value.Objects.Count, Version = version, New = discoveredCount, Device = header.DeviceIdText, Time = Time(readAt) });

            if (!await ConfirmPromoteAsync(message) || disposed || device != DeviceId)
            {
                return;
            }

            List<Error> errors;
            if (held.IsError)
            {
                ErrorOr<CreateFirmwareObjectListCommandResponse> created =
                    await Dispatcher.SendAsync(new CreateFirmwareObjectListCommand(reference, profileId));
                errors = created.IsError ? created.Errors : [];
            }
            else
            {
                ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted =
                    await Dispatcher.SendVersionedAsync(new PromoteCosemObjectListCommand(reference, profileId), held.Value.Version);
                errors = promoted.IsError ? promoted.Errors : [];
            }

            if (disposed || device != DeviceId)
            {
                return;
            }

            if (errors.Count == 0)
            {
                Snackbar.Add(Localizer.Text(CosemUiTexts.PromoteDone, new { Version = version }), Severity.Success);
            }
            else if (errors.Any(error => VersionErrors.IsStale(error) || error.Type == ErrorType.Conflict))
            {
                // Someone else saved a list first: nothing was replaced, and nothing is sent again.
                Snackbar.Add(Localizer.Text(CosemUiTexts.PromoteChanged, new { Version = version }), Severity.Warning);
            }
            else
            {
                ErrorPresenter.Notify(errors);
            }

            // The state is read again whatever happened: the list, the meter's read or its firmware may all have moved.
            await LoadObjectListAsync(profileId);
        }
        finally
        {
            promoting = false;
            if (!disposed)
            {
                StateHasChanged();
            }
        }
    }

    private async Task<bool> ConfirmPromoteAsync(string message)
    {
        bool? confirmed = await Dialogs.ShowMessageBoxAsync(
            Localizer.Text(CosemUiTexts.PromoteTitle),
            message,
            yesText: Localizer.Text(CosemUiTexts.PromoteYes),
            cancelText: Localizer.Text(CommonTexts.Cancel));

        return confirmed == true;
    }

    // The steps run one after another under one key: the key is cleared only when the whole sequence ends, never between steps.
    // The next step is asked for only once the one before it succeeded, so a step may be worked out from what that one read.
    // True when at least one step started.
    private async Task<bool> SendSequenceAsync(CosemObjectDefinition obj, string key, IAsyncEnumerable<ITaskCommand> steps)
    {
        Guid device = loadedDevice ?? Guid.Empty;
        bool started = false;
        sequence = true;
        sendingKey = key;
        sendingObject = IdentityOf(obj);

        try
        {
            await foreach (ITaskCommand step in steps)
            {
                if (disposed || loadedDevice != device || !await StartRunAsync(new CosemSend(step, null)))
                {
                    return started;
                }

                started = true;
                if (!await runEnd!.Task)
                {
                    return started;
                }
            }

            return started;
        }
        finally
        {
            sequence = false;
            sendingKey = null;
        }
    }

    // "Last rows": entries_in_use (n) first, then entries max(1, n - rows + 1) to n, so never past the buffer's last row (a meter
    // refuses that). Nothing more for an empty buffer, a value that does not read (said to the person), or a page that moved to another device.
    private async IAsyncEnumerable<ITaskCommand> LastRowsSteps(CosemObjectDefinition obj, byte index, int rows)
    {
        Guid? device = loadedDevice;
        yield return ReadAttribute(obj, EntriesInUseIndex);

        if (await ValuesReadAsync(obj, device) is not { } read)
        {
            yield break;
        }

        if (read.FirstOrDefault(value => value.Index == EntriesInUseIndex) is not { } entries
            || CosemValueFormatter.UInt32(entries.ResultXml) is not { } inUse)
        {
            Snackbar.Add(Localizer.Text(CosemUiTexts.EntriesUnreadable), Severity.Warning);
            yield break;
        }

        if (inUse == 0)
        {
            Snackbar.Add(Localizer.Text(CosemUiTexts.NoRows), Severity.Info);
            yield break;
        }

        uint wanted = (uint)Math.Clamp(rows, 1, CosemAccessSelection.MaxEntries);
        uint from = inUse > wanted ? inUse - wanted + 1 : 1;
        yield return ReadAttribute(obj, index) with { Selection = CosemSelection.ByEntry(from, inUse) };
    }

    // The object's latest values, for a step worked out from what the one before it read; null when the page moved on or they
    // could not be read (said to the person).
    private async Task<IReadOnlyList<CosemAttributeValue>?> ValuesReadAsync(CosemObjectDefinition obj, Guid? device)
    {
        if (header?.ProfileId is not { } profileId)
        {
            return null;
        }

        ErrorOr<CosemObjectValuesResponse> read = await Dispatcher.SendAsync(new GetCosemObjectValuesQueryCommand(profileId, obj.ClassId, obj.Obis));
        if (disposed || loadedDevice != device)
        {
            return null;
        }

        if (read.IsError)
        {
            ErrorPresenter.Notify(read.FirstError);
            return null;
        }

        return read.Value.Values;
    }

    private static bool IsReconnect(CosemRowSend row) =>
        row.CosemObject.ClassId == DisconnectClass && row.Command is { Operation: CosemOperation.Action, Index: RemoteReconnectIndex };

    // A reconnect that succeeded may only have armed the meter (control modes 1, 3, 5 and 6: a person must push its button), so
    // the control state is read after it and said. A state that does not read shows in its row as it came.
    private async IAsyncEnumerable<ITaskCommand> ReconnectSteps(CosemRowSend row)
    {
        Guid? device = loadedDevice;
        yield return Template(row);
        yield return ReadAttribute(row.CosemObject, ControlStateIndex);

        IReadOnlyList<CosemAttributeValue>? read = await ValuesReadAsync(row.CosemObject, device);
        if (read?.FirstOrDefault(value => value.Index == ControlStateIndex) is not { } state)
        {
            yield break;
        }

        (TextDefinition Text, Severity Severity)? said = CosemValueFormatter.Enum(state.ResultXml) switch
        {
            0 => (CosemUiTexts.SupplyDisconnected, Severity.Warning),
            1 => (CosemUiTexts.SupplyConnected, Severity.Success),
            2 => (CosemUiTexts.SupplyWaitsForButton, Severity.Warning),
            _ => null,
        };

        if (said is { } message)
        {
            Snackbar.Add(Localizer.Text(message.Text), message.Severity);
        }
    }

    // Starts the task, after the confirmation where there is one; false when nothing started. The run's end is awaited
    // through runEnd, which the requests' re-read completes (true when the request succeeded).
    private async Task<bool> StartRunAsync(CosemSend send)
    {
        if (busy || header?.ProfileId is not { } profileId)
        {
            return false;
        }

        // The profile and its device are taken together, before the confirm can take its time.
        Guid device = DeviceId;

        // Busy before the confirm: a second click while the first one's dialog is open sends nothing.
        busy = true;

        try
        {
            // The page moved to another device while the person confirmed: that meter is no longer on screen.
            if (send.Confirm is { } confirm && (!await ConfirmAsync(confirm) || device != DeviceId))
            {
                return false;
            }

            ErrorOr<TaskRunStartedResponse> started =
                await Dispatcher.StartTaskAsync(send.Template, [new TaskTarget(profileId.Value)]);

            if (started.IsError)
            {
                ErrorPresenter.Notify(started.Errors);
                return false;
            }

            // The page moved to another device while the task was starting: its run is not followed here.
            if (device != DeviceId)
            {
                return false;
            }

            runGeneration++;
            runId = started.Value.Run.RunId;
            current = null;
            runFailure = null;
            queued = true;
            runEnd = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        finally
        {
            busy = false;
        }

        await RefreshAsync(quietly: false);
        return true;
    }

    // The task command of a row, on the page's profile (the send fills in its id).
    private ITaskCommand Template(CosemRowSend row)
    {
        var target = new DeviceProfileId(Guid.Empty);
        CosemRowCommand command = row.Command;
        CosemObjectDefinition obj = row.CosemObject;

        return command.Sends switch
        {
            CosemSendKind.Read => ReadAttribute(obj, command.Index),
            CosemSendKind.ReadByDate => ReadAttribute(obj, command.Index) with { Selection = row.Selection },
            CosemSendKind.ReadByMeter => ReadAttribute(obj, command.Index) with { MeterSelection = row.MeterSelection },
            CosemSendKind.ReadLastRows => throw new InvalidOperationException("Last rows is a sequence of reads, not one task."),
            CosemSendKind.Discover => Discover(),
            CosemSendKind.Write => Write(row),
            _ => new SendCosemRequestCommand(target, command.Operation, obj.ClassId, obj.Obis, command.Index, FreeFormValue(row)),
        };
    }

    // The task is stored with its command, so a value with a secret leaves the page protected.
    private WriteCosemObjectCommand Write(CosemRowSend row)
    {
        CosemRowCommand command = row.Command;
        string? value = command.ValueKind is CosemValueKind.TypedValue or CosemValueKind.Shaped ? row.Value : null;
        bool secret = value is not null && command.Shape is { } shape && CosemShapeSecrets.Has(shape);

        return new WriteCosemObjectCommand(
            new DeviceProfileId(Guid.Empty), command.CatalogEntry!, row.Clock, secret ? Protector.Protect(value!) : value, row.ConfirmedName, secret);
    }

    private static ReadCosemObjectListCommand Discover() => new(new DeviceProfileId(Guid.Empty));

    private static ReadCosemAttributeCommand ReadAttribute(CosemObjectDefinition obj, byte index) =>
        new(new DeviceProfileId(Guid.Empty), obj.ClassId, obj.Obis, index);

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
        Navigation.NavigateTo(Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>
        {
            ["obis"] = item.Obis,
            ["class"] = (int)item.ClassId,
        }));

    private async Task OpenFreeFormAsync()
    {
        IDialogReference dialog = await Dialogs.ShowAsync<CosemFreeFormDialog>(
            Localizer.Text(CosemUiTexts.FreeForm),
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true });

        DialogResult? result = await dialog.Result;
        if (result is { Canceled: false, Data: CosemSend send } && !Working)
        {
            await SendAsync(send);
        }
    }

    // A large value of the selected object's attribute, in the result dialog.
    private async Task ViewAsync(CosemValueView view)
    {
        CosemObjectDefinition? selected = Selected;
        string title = Localizer.Text(CosemUiTexts.View);
        if (selected is not null)
        {
            title = Names.ObjectName(selected) is { } name ? Localizer.Text(name) : selected.Key;
        }

        await ShowResultAsync(title, selected?.Obis ?? string.Empty, view);
    }

    // A request's result in the dialog: its value formatted by its data type, else why it has none.
    private async Task OpenResultAsync(CosemRequestItem item)
    {
        string subtitle = Localizer.Text(CosemUiTexts.Sent, new { Time = Time(item.RequestedAtUtc) })
            + " · " + Localizer.Text(CosemUiTexts.StatusText(item.Status, ThroughGateway));

        await ShowResultAsync(CosemRequestText.Label(Localizer, item, Formatter, timeZone, Names), subtitle, CosemRequestText.ResultView(Localizer, item, Names));
    }

    private string Time(DateTime utc) =>
        Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);

    private async Task ShowResultAsync(string title, string subtitle, CosemValueView view)
    {
        DialogParameters<CosemResultDialog> parameters = new()
        {
            { dialog => dialog.Subtitle, subtitle },
            { dialog => dialog.View, view },
        };

        await Dialogs.ShowAsync<CosemResultDialog>(
            title, parameters, new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true });
    }

    private async Task LoadValuesAsync(bool quietly)
    {
        CosemObjectDefinition? selected = Selected;
        loadedObject = IdentityOf(selected);

        if (selected is null || header?.ProfileId is not { } profileId)
        {
            values = [];
            return;
        }

        Guid device = DeviceId;
        ErrorOr<CosemObjectValuesResponse> read =
            await Dispatcher.SendAsync(new GetCosemObjectValuesQueryCommand(profileId, selected.ClassId, selected.Obis));

        // Another object (or device) was selected while this was read: its values are not these.
        if (IdentityOf(Selected) != IdentityOf(selected) || device != DeviceId)
        {
            return;
        }

        if (read.IsError)
        {
            // Every row would read "Not read": the person is told why, except by a quiet re-read, which tries again.
            if (!quietly)
            {
                ErrorPresenter.Notify(read.FirstError);
            }

            values = [];
            return;
        }

        values = read.Value.Values;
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
        source = CosemTreeSource.Standard(header.Standard is { } standard ? Standards.ObjectsOf(standard, header.Kind) : CosemObjectList.Empty);

        // On the current scope, where the page's query checked the read right: one rule for every right the page shows.
        canWrite = await Authorization.CurrentUserHasAsync(DeviceProfilePermissions.CosemWrite);
        canFreeForm = await Authorization.CurrentUserHasAsync(DeviceProfilePermissions.CosemFreeForm);
        CanPromote = await Authorization.CurrentUserHasAsync(FirmwareObjectListPermissions.Update)
            && await Authorization.CurrentUserHasAsync(DeviceModelProfilePermissions.Read);

        if (header.ProfileId is { } profileId)
        {
            await LoadObjectListAsync(profileId);
        }

        await RefreshAsync(quietly: false, reloadValues: true);
        await RefreshPresenceAsync();
    }

    // The meter's stored object list becomes the tree; a failed read leaves the tree as it is (the standard's on a first load).
    // Written only while the same device is loaded: a read that outlived a device switch is that other device's.
    // False when the stored list could not be read (the query failed); a stale answer to a device switch is not a failure.
    private async Task<bool> LoadObjectListAsync(DeviceProfileId profileId)
    {
        Guid? asked = loadedDevice;
        ErrorOr<CosemObjectListResponse> stored = await Dispatcher.SendAsync(new GetCosemObjectListQueryCommand(profileId));

        if (stored.IsError)
        {
            return false;
        }

        if (loadedDevice != asked || header?.ProfileId != profileId || header.Standard is not { } standard)
        {
            return true;
        }

        source = CosemTreeSource.From(stored.Value, Standards.ObjectsOf(standard, header.Kind));
        firmware = stored.Value.Firmware;
        discoveredCount = stored.Value.Objects.Count;
        return true;
    }

    private static (ushort ClassId, string Obis)? IdentityOf(CosemObjectDefinition? obj) => obj is null ? null : (obj.ClassId, obj.Obis);

    private static bool IsAssociation(string obis) =>
        string.Equals(CosemTreeSource.Normalize(obis), AssociationObjectList.Obis, StringComparison.Ordinal);

    internal Task ReloadAsync()
    {
        loadedDevice = null;
        return OnParametersSetAsync();
    }

    // Reads the requests again: the history page, the run's request (else the newest) and, once a run has ended (or when asked
    // to), the selected object's latest values. A re-read that was under way when another run began is stale: it writes the
    // history it read and nothing about the run.
    private async Task RefreshAsync(bool quietly, bool reloadValues = false)
    {
        if (disposed || header?.ProfileId is not { } profileId)
        {
            return;
        }

        int asked = runGeneration;
        Guid device = DeviceId;
        TaskCompletionSource<bool>? waiting = runEnd;
        bool wasUnfinished = Unfinished;

        ErrorOr<CosemRequestsResponse> result =
            await Dispatcher.SendAsync(new GetCosemRequestsQueryCommand(profileId, runId, historyPage, historyPageSize));

        if (result.IsError)
        {
            if (!quietly)
            {
                ErrorPresenter.Notify(result.FirstError);
            }

            return;
        }

        // Another device was opened while this was read: the requests are that other device's, so nothing is written.
        if (device != DeviceId || header?.ProfileId != profileId)
        {
            return;
        }

        history = result.Value.Items;
        total = result.Value.TotalCount;

        // A re-read that throws must still settle the run, or a sequence waiting for its end would wait for ever.
        try
        {
            if (asked != runGeneration)
            {
                return;
            }

            latestFinished = result.Value.LatestFinished;

            // A run that ended without a request keeps saying why until the next send or reload.
            if (runFailure is null)
            {
                current = result.Value.Current;
                queued = runId is not null && current is null;

                if (queued && runId is { } run)
                {
                    await FollowRunAsync(profileId, run, asked);
                }
            }

            // A Discover (or any Get of the object_list) succeeded since the tree was read: the Connector stored a new
            // list. After following the run, which may have read the request that ended it. The values follow the selection.
            if (latestFinished is { Operation: CosemOperation.Get, ClassId: AssociationObjectList.ClassId, Index: AssociationObjectList.Index, Status: CosemRequestStatus.Succeeded } listRead
                && listRead.Id != objectListLoadedFor
                && IsAssociation(listRead.Obis))
            {
                Guid? previous = objectListLoadedFor;
                objectListLoadedFor = listRead.Id;
                if (!await LoadObjectListAsync(profileId) && objectListLoadedFor == listRead.Id)
                {
                    // The query failed: give the claim back, so the next refresh tries again.
                    objectListLoadedFor = previous;
                }
            }

            if (!Unfinished && (reloadValues || wasUnfinished || IdentityOf(Selected) != loadedObject))
            {
                await LoadValuesAsync(quietly);
            }
        }
        finally
        {
            if (asked == runGeneration)
            {
                Settle(waiting);
            }
        }
    }

    // The run is over (its request final, or its item ended without one): the spinner goes unless a sequence goes on, and
    // whoever awaits the run's end is told whether its request succeeded.
    private void Settle(TaskCompletionSource<bool>? waiting)
    {
        if (Unfinished)
        {
            return;
        }

        if (!sequence)
        {
            sendingKey = null;
        }

        waiting?.TrySetResult(runFailure is null && current is { Status: CosemRequestStatus.Succeeded });
    }

    // Still no request for the run: once its item is final it will write none, so "Queued" ends (and with it the poll) and
    // the card says why. The item may have written its row just after the requests were read, so they are read once more.
    private async Task FollowRunAsync(DeviceProfileId profileId, Guid run, int asked)
    {
        ErrorOr<IReadOnlyCollection<TaskRunItemListItem>> items = await Dispatcher.SendAsync(new GetTaskRunItemsQuery(Schema, run));
        if (items.IsError || CosemRunItems.Finished(items.Value) is not { } item)
        {
            return;
        }

        ErrorOr<CosemRequestsResponse> again =
            await Dispatcher.SendAsync(new GetCosemRequestsQueryCommand(profileId, run, historyPage, historyPageSize));

        // Another run began while this one was read: nothing of this one is written.
        if (asked != runGeneration)
        {
            return;
        }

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

    // The history table asks for another page or page size (1-based page): the requests are read again for it.
    private async Task<TableData<CosemRequestItem>> LoadHistoryPageAsync(int page, int pageSize)
    {
        historyPage = page;
        historyPageSize = pageSize;
        await RefreshAsync(quietly: false);
        StateHasChanged();

        return new TableData<CosemRequestItem> { Items = history, TotalItems = total };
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

    /// <summary>
    /// Reads the sign on each tick until the page is disposed. Not on <see cref="PollAsync"/>'s ticks, which read only while a
    /// request is unfinished.
    /// </summary>
    internal Task PollPresenceAsync(PeriodicTimer timer) =>
        DevicePresenceSign.PollAsync(timer, () => disposed, RefreshPresenceAsync);

    /// <summary>
    /// Reads whether the device is connected, and nothing else. The page renders only when that changed. The last state stays when
    /// the read fails, which never fails the page.
    /// </summary>
    internal async Task RefreshPresenceAsync()
    {
        if (disposed || header?.ProfileId is null)
        {
            return;
        }

        Guid device = DeviceId;
        int asked = ++presenceReads;

        try
        {
            (bool answered, DevicePresenceQueryResponse? state) = await DevicePresenceSign.ReadAsync(Dispatcher, device);

            if (!answered || disposed || device != DeviceId || asked != presenceReads || presence == (device, state))
            {
                return;
            }

            presence = (device, state);
            StateHasChanged();
        }
        catch (Exception exception)
        {
            // Nothing awaits a tick: a failed read is logged, and the next tick tries again.
            LogPresenceFailed(Logger, exception);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The COSEM commands page could not read whether the device is connected.")]
    private static partial void LogPresenceFailed(ILogger logger, Exception exception);
}
