using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Application.Tasks.Queries;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The Connection panel on DeviceManagement's device page (panel key <c>dm.device</c>): the device's communication profile read by
/// DeviceManagement's id, each setting's effective value and where it comes from, and the actions its reader holds the right for
/// on the current scope. A key is shown only as Set or Not set, never its bytes, and so is the password of a device that signs
/// in with one, which has no keys here; nor has a meter whose gateway signs in for it. The profile and its version are read again when
/// the page's generation moves and after every write, so the next write is sent at the version just read.
/// Whether the device is connected is read alone, every 15 seconds while the panel is open.
/// </summary>
public sealed partial class DeviceConnectionPanel : IDisposable
{
    // The Connector's schema, where its task runs live (DeviceCommunicationDbContext.Schema, which Presentation cannot reference).
    private const string Schema = "dc";

    private static readonly TimeSpan readPoll = TimeSpan.FromSeconds(1);

    private PeriodicTimer? presenceTimer;
    private DevicePresenceQueryResponse? presence;
    private bool gone;
    private PanelState state = PanelState.Loading;
    private SerginProblem? problem;
    private TimeZoneInfo timeZone = TimeZoneInfo.Utc;
    private (Guid RecordId, int Generation)? loadedFor;
    private bool canRead;
    private bool canUpdate;
    private bool canKeys;
    private bool canCosemRead;
    private bool busy;
    private bool reading;

    // Counts the reads of the record, so that the gateway's address list is read with it.
    private int reads;

    private enum PanelState
    {
        Loading,
        Hidden,
        NotOpened,
        NotPermitted,
        Failed,
        Loaded,
    }

    /// <summary>The page's record (DeviceManagement's device id) and generation.</summary>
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
    private IUiTimeZoneStore TimeZones { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private DeviceStandardRegistry Standards { get; set; } = default!;

    [Inject]
    private TextCatalog Texts { get; set; } = default!;

    [Inject]
    private ILogger<DeviceConnectionPanel> Logger { get; set; } = default!;

    /// <summary>How long Read now follows its run; the run itself has no such limit.</summary>
    internal TimeSpan ReadLimit { get; set; } = TimeSpan.FromSeconds(75);

    /// <summary>The version of the profile as last read: what a write sent from here is checked against.</summary>
    internal RowVersion? LoadedVersion { get; private set; }

    private DeviceProfileQueryResponse? Record { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (loadedFor == (Context.RecordId, Context.Generation))
        {
            return;
        }

        loadedFor = (Context.RecordId, Context.Generation);
        await LoadAsync();
    }

    // Polling starts here too: a prerendered panel is never disposed by a circuit, so it must hold no timer.
    // The browser's zone is asked after the first render: JS interop is not available while prerendering, where the time shows
    // in the app-wide default zone.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && !gone)
        {
            presenceTimer = new PeriodicTimer(DevicePresenceSign.PollInterval);
            _ = PollPresenceAsync(presenceTimer);

            timeZone = await TimeZones.GetTimeZoneAsync();

            if (Record?.LastReadAtUtc is not null || Record?.ReportedFirmwareAtUtc is not null || presence?.ConnectedSinceUtc is not null)
            {
                StateHasChanged();
            }
        }
    }

    /// <summary>The Set keys dialog's parameters: the profile and the version this panel read it at.</summary>
    internal DialogParameters<SetKeysDialog> SetKeysParameters() => new()
    {
        { dialog => dialog.Id, Record!.Id },
        { dialog => dialog.Version, LoadedVersion! },
    };

    /// <summary>The Edit connection dialog's parameters: the profile and the version this panel read it at.</summary>
    internal DialogParameters<EditDeviceConnectionDialog> EditParameters() => new()
    {
        { dialog => dialog.Record, Record! },
        { dialog => dialog.Version, LoadedVersion! },
    };

    private async Task LoadAsync()
    {
        ErrorOr<Versioned<DeviceProfileQueryResponse>> result =
            await Dispatcher.SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(Context.RecordId));

        if (result.IsError)
        {
            Record = null;
            presence = null;
            LoadedVersion = null;
            state = await StateOfAsync(result.FirstError);

            return;
        }

        reads++;
        Record = result.Value.Value;
        LoadedVersion = result.Value.Version;
        presence = new DevicePresenceQueryResponse(Record.GatewayDeviceId, Record.ConnectedSinceUtc, Record.GatewayConnected);
        canRead = await ScopeAuthorization.CurrentUserHasAsync(DeviceProfilePermissions.Read);
        canUpdate = await ScopeAuthorization.CurrentUserHasAsync(DeviceProfilePermissions.Update);
        canKeys = await ScopeAuthorization.CurrentUserHasAsync(DeviceProfilePermissions.Keys);
        canCosemRead = await ScopeAuthorization.CurrentUserHasAsync(DeviceProfilePermissions.CosemRead);
        state = PanelState.Loaded;
    }

    // An error's own description is plain English and never shown: each case is a text of the panel's. A caller who may read
    // profiles on no scope at all, or a device out of reach, gets no panel.
    private async Task<PanelState> StateOfAsync(Error error)
    {
        if (error.Code == DeviceProfileErrorCodes.NotOpened)
        {
            return PanelState.NotOpened;
        }

        if (error.Code == DeviceProfileErrorCodes.NotPermittedOnScope)
        {
            return PanelState.NotPermitted;
        }

        if (error.Type == ErrorType.Forbidden)
        {
            return await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(DeviceProfilePermissions.Read)
                ? PanelState.NotPermitted
                : PanelState.Hidden;
        }

        if (error.Type == ErrorType.NotFound)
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

    private async Task EditAsync()
    {
        if (Record is null || LoadedVersion is null)
        {
            return;
        }

        IDialogReference dialog = await DialogService.ShowAsync<EditDeviceConnectionDialog>(
            Localizer.Text(DeviceProfileUiTexts.EditConnection),
            EditParameters(),
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

        await dialog.Result;

        // Reload however the dialog closed: a stale answer closes it, and the next open must send the version just read.
        await ReloadAsync();
    }

    private async Task SetKeysAsync()
    {
        if (Record is null || LoadedVersion is null)
        {
            return;
        }

        IDialogReference dialog = await DialogService.ShowAsync<SetKeysDialog>(
            Localizer.Text(DeviceProfileUiTexts.SetKeys),
            SetKeysParameters(),
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

        await dialog.Result;
        await ReloadAsync();
    }

    // The busy flag holds from the click to the reload, so a double click opens one dialog.
    private async Task SetPasswordAsync()
    {
        if (busy || Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            IDialogReference dialog = await DialogService.ShowAsync<SetPasswordDialog>(
                Localizer.Text(DeviceProfileUiTexts.SetPassword),
                new DialogParameters<SetPasswordDialog>
                {
                    { password => password.Id, Record.Id },
                    { password => password.Version, LoadedVersion },
                },
                new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

            await dialog.Result;
            await LoadAsync();
        }
        finally
        {
            busy = false;
        }
    }

    // The busy flag holds from the click to the reload, so a double click opens one dialog.
    private async Task SetAddressAsync()
    {
        if (busy || LoadedVersion is null || Record is not { GatewayDeviceId: { } gateway } profile)
        {
            return;
        }

        busy = true;

        try
        {
            await DialogService.ShowSetGatewayAddressAsync(
                Localizer,
                new GatewayMeterAddress(
                    profile.Id, LoadedVersion, profile.DeviceIdText, gateway, profile.GatewayDeviceIdText,
                    profile.GatewayNetworkId, profile.GatewayPhysicalAddress, profile.GatewaySignsIn));
            await LoadAsync();
        }
        finally
        {
            busy = false;
        }
    }

    private async Task ClearKeyAsync(DeviceKeyKind key)
    {
        if (await DialogService.ConfirmDeleteAsync(
            Localizer,
            DeviceProfileUiTexts.ClearKeyConfirmTitle,
            DeviceProfileUiTexts.ClearKeyConfirm,
            confirmText: DeviceProfileUiTexts.Clear))
        {
            await SendAsync(
                new ClearDeviceKeyCommand(new DeviceProfileId(Record!.Id), key), DeviceProfileUiTexts.KeyCleared);
        }
    }

    private async Task ClearPasswordAsync()
    {
        if (busy || Record is null)
        {
            return;
        }

        var id = new DeviceProfileId(Record.Id);

        if (await DialogService.ConfirmDeleteAsync(
            Localizer,
            DeviceProfileUiTexts.ClearPassword,
            DeviceProfileUiTexts.ClearPasswordConfirm,
            confirmText: DeviceProfileUiTexts.Clear))
        {
            await SendAsync(new ClearDevicePasswordCommand(id), DeviceProfileUiTexts.PasswordCleared);
        }
    }

    /// <summary>
    /// Read now: starts <see cref="ReadDeviceFirmwareCommand"/> on this profile and follows its run until the item is final (or
    /// a limit passes), then reads the profile again. A run that did not succeed (an unconnected meter, another request in
    /// progress) says why in a snackbar; the run's own state is the only truth, so nothing is guessed from the profile.
    /// </summary>
    internal async Task ReadNowAsync()
    {
        if (busy || reading || Record is null)
        {
            return;
        }

        reading = true;

        try
        {
            ErrorOr<TaskRunStartedResponse> started = await Dispatcher.StartTaskAsync(
                new ReadDeviceFirmwareCommand(new DeviceProfileId(Guid.Empty)), [new TaskTarget(Record.Id)]);

            if (started.IsError)
            {
                ErrorPresenter.Notify(started.Errors);
            }
            else
            {
                await FollowReadAsync(started.Value.Run.RunId);
            }
        }
        finally
        {
            reading = false;
        }

        if (!gone)
        {
            await ReloadAsync();
        }
    }

    private async Task FollowReadAsync(Guid run)
    {
        DateTime limit = DateTime.UtcNow + ReadLimit;

        while (!gone && DateTime.UtcNow < limit)
        {
            ErrorOr<IReadOnlyCollection<TaskRunItemListItem>> items = await Dispatcher.SendAsync(new GetTaskRunItemsQuery(Schema, run));

            if (!items.IsError && CosemRunItems.Finished(items.Value) is { } item)
            {
                if (item.Status != TaskRunItemStatus.Succeeded)
                {
                    Snackbar.Add(CosemRequestText.RunItemFailure(Localizer, item.ErrorCode, item.ErrorDescription), Severity.Warning);
                }

                return;
            }

            await Task.Delay(readPoll);
        }

        // Behind a busy gateway a request waits for its turn longer than this follows it.
        if (!gone)
        {
            Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.ReadContinues), Severity.Info);
        }
    }

    /// <summary>Reads the sign on each tick until the panel is disposed.</summary>
    internal Task PollPresenceAsync(PeriodicTimer timer) =>
        DevicePresenceSign.PollAsync(timer, () => gone, RefreshPresenceAsync);

    /// <summary>
    /// Reads whether the shown device is connected, and nothing else, so a dialog opened from here keeps its record and version.
    /// A refusal (the right was taken away, or the device or its profile is gone) clears the sign. The last state stays when the read
    /// fails otherwise, and when the panel shows another device or read its record again meanwhile.
    /// </summary>
    internal async Task RefreshPresenceAsync()
    {
        Guid device = Context.RecordId;
        int read = reads;

        if (gone || Record?.DeviceId != device)
        {
            return;
        }

        try
        {
            (bool answered, DevicePresenceQueryResponse? now) = await DevicePresenceSign.ReadAsync(Dispatcher, device);

            if (gone || device != Context.RecordId || device != Record?.DeviceId || read != reads)
            {
                return;
            }

            if (answered && now != presence)
            {
                presence = now;
                StateHasChanged();
            }
        }
        catch (Exception exception)
        {
            // Nothing awaits a tick: a failed read is logged, and the next tick tries again.
            LogPresenceFailed(Logger, exception);
        }
    }

    // The panel went away: a wait for a read or a presence answer ends at its next step and nothing more is shown.
    public void Dispose()
    {
        gone = true;
        presenceTimer?.Dispose();
    }

    private Task ClearConnectionProfileAsync() =>
        SendAsync(new ClearDeviceConnectionProfileCommand(new DeviceProfileId(Record!.Id)), DeviceProfileUiTexts.ConnectionProfileCleared);

    private Task HistoryAsync() =>
        DialogService.ShowInfoAsync(
            Localizer.Text(DeviceProfileUiTexts.History),
            () => Dispatcher.SendAsync(new GetDeviceProfileAuditQueryCommand(new DeviceProfileId(Record!.Id))),
            LoadedVersion);

    // One write at the version this panel read, then the profile is read again either way: a stale answer means the record
    // moved on, and the next write must be sent at its new version.
    private async Task SendAsync<TResponse>(MediatR.IRequest<ErrorOr<TResponse>> command, TextDefinition done)
    {
        if (LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            ErrorOr<Versioned<TResponse>> result = await Dispatcher.SendVersionedAsync(command, LoadedVersion);

            if (result.IsError)
            {
                ConnectionErrors.Notify(ErrorPresenter, Snackbar, Localizer, result.Errors);
            }
            else
            {
                Snackbar.Add(Localizer.Text(done), Severity.Success);
            }
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }

    private (TextDefinition Text, bool Connected)? Sign => DevicePresenceSign.Of(presence);

    private string ConnectedSinceText(DateTime sinceUtc) =>
        Localizer.Text(
            DeviceProfileUiTexts.ConnectedSince,
            new { Time = Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc)), timeZone) });

    private static Color StatusColor(DeviceProfileQueryResponse profile) =>
        profile.Status == nameof(DeviceProfileStatus.Ready) ? Color.Success : Color.Warning;

    private string StatusText(DeviceProfileQueryResponse profile) =>
        Localizer.Text(profile.Status == nameof(DeviceProfileStatus.Ready) ? DeviceProfileTexts.Ready : DeviceProfileTexts.Pending);

    private string? PendingText(DeviceProfileQueryResponse profile) =>
        profile.Status == nameof(DeviceProfileStatus.Pending) && profile.PendingReason is { } reason
            ? Localizer.Text(DeviceProfileTexts.PendingReasonValues.For(reason))
            : null;

    private string SourceText(ValueSource source) => Localizer.Text(DeviceProfileTexts.ValueSourceValues.For(source));

    // "From firmware {version}" names the version the model's override is for; the other sources are their plain words.
    private string ConnectionSourceText(DeviceProfileQueryResponse profile) =>
        profile.ConnectionProfileSource == ValueSource.FromFirmware && profile.ConnectionProfileFirmwareVersion is { } version
            ? Localizer.Text(DeviceProfileUiTexts.FromFirmware, new { Version = version })
            : SourceText(profile.ConnectionProfileSource);

    private static bool IsGateway(DeviceProfileQueryResponse profile) => profile.Kind == DeviceKindNames.Gateway;

    private bool SignsInWithPassword(DeviceProfileQueryResponse profile) =>
        Standards.Get(profile.Standard).SignIn == DeviceSignIn.Password;

    // A meter whose gateway signs in for it needs none, whatever its own standard.
    private bool UsesKeys(DeviceProfileQueryResponse profile) => !SignsInWithPassword(profile) && !profile.GatewaySignsIn;

    private string AddressSource(DeviceProfileQueryResponse profile) =>
        profile.GatewayPhysicalAddress is null ? string.Empty : SourceText(ValueSource.Own);

    // The limit is the effective connection profile's, so it comes from where that comes from.
    private string ServedAtOnceText(DeviceProfileQueryResponse profile) => profile.MaxParallelAssociations switch
    {
        null => SourceText(ValueSource.NotSet),
        1 => Localizer.Text(DeviceProfileUiTexts.ServedOneByOne, new { Count = Formatter.Number(1) }),
        { } limit => Localizer.Text(DeviceProfileUiTexts.ServedInterleaved, new { Count = Formatter.Number(limit) }),
    };

    private string ReadAtText(DateTime readAtUtc) =>
        Localizer.Text(
            DeviceProfileUiTexts.ReadAt,
            new { Time = Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(readAtUtc, DateTimeKind.Utc)), timeZone) });

    // Only a difference is flagged; Matches is the good answer; the two states with nothing to compare stay neutral.
    private static Color ObjectListColor(ObjectListState state) => state switch
    {
        ObjectListState.Matches => Color.Success,
        ObjectListState.Differs => Color.Warning,
        _ => Color.Default,
    };

    private string ObjectListText(ObjectListState state) => Localizer.Text(DeviceProfileTexts.ObjectListStateValues.For(state));

    private string KeyText(ValueSource source) =>
        Localizer.Text(source == ValueSource.NotSet ? DeviceProfileUiTexts.KeyNotSet : DeviceProfileUiTexts.KeySet);

    private string SystemTitleSource(DeviceProfileQueryResponse profile) =>
        (profile.SystemTitleHex, Standards.Get(profile.Standard).DerivesSystemTitle) switch
        {
            (null, _) => SourceText(ValueSource.NotSet),
            (_, true) => Localizer.Text(DeviceProfileUiTexts.Derived),
            _ => SourceText(ValueSource.Own),
        };

    private string PushCounterText(DeviceProfileQueryResponse profile) =>
        profile.HighestPushCounter is { } counter ? counter.ToString("N0", Formatter.Culture) : string.Empty;

    private string LastReadText(DeviceProfileQueryResponse profile) =>
        profile.LastReadAtUtc is { } readAt
            ? Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(readAt, DateTimeKind.Utc)), timeZone)
            : Localizer.Text(DeviceProfileUiTexts.NeverRead);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Connection panel could not read whether the device is connected.")]
    private static partial void LogPresenceFailed(ILogger logger, Exception exception);
}
