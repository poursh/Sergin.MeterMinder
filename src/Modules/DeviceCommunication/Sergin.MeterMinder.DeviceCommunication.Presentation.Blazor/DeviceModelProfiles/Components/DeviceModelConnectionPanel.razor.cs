using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearFirmwareConnection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;

/// <summary>
/// The Connection panel on DeviceManagement's device model page (panel key <c>dm.device-model</c>): the model's Connector
/// profile read by DeviceManagement's id, how many of its devices inherit its keys, and the actions its reader holds the right
/// for on any scope (model profiles are global). A key, or the password of a standard that
/// signs in with one, is shown only as Set or Not set. The profile and its version are read
/// again when the page's generation moves and after every write, so the next write is sent at the version just read.
/// </summary>
public sealed partial class DeviceModelConnectionPanel
{
    private PanelState state = PanelState.Loading;
    private SerginProblem? problem;
    private (Guid RecordId, int Generation)? loadedFor;
    private bool canRead;
    private bool canUpdate;
    private bool canKeys;
    private bool canEditLists;
    private bool busy;

    private enum PanelState
    {
        Loading,
        Hidden,
        NotOpened,
        Failed,
        Loaded,
    }

    /// <summary>The page's record (DeviceManagement's device model id) and generation.</summary>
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
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private DeviceStandardRegistry Standards { get; set; } = default!;

    [Inject]
    private TextCatalog Texts { get; set; } = default!;

    /// <summary>The version of the model profile as last read: what a write sent from here is checked against.</summary>
    internal RowVersion? LoadedVersion { get; private set; }

    private DeviceModelConnectionResponse? Loaded { get; set; }

    private DeviceModelProfileQueryResponse? Record => Loaded?.Profile;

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
        ErrorOr<Versioned<DeviceModelConnectionResponse>> result =
            await Dispatcher.SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(Context.RecordId));

        if (result.IsError)
        {
            Loaded = null;
            LoadedVersion = null;
            state = StateOf(result.FirstError);

            return;
        }

        Loaded = result.Value.Value;
        LoadedVersion = result.Value.Version;
        canRead = await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(DeviceModelProfilePermissions.Read);
        canUpdate = await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(DeviceModelProfilePermissions.Update);
        canKeys = await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(DeviceModelProfilePermissions.Keys);
        canEditLists = await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(FirmwareObjectListPermissions.Update);
        state = PanelState.Loaded;
    }

    // An error's own description is plain English and never shown: each case is a text of the panel's. A caller without the
    // read right on any scope, or a model that does not exist, gets no panel.
    private PanelState StateOf(Error error)
    {
        if (error.Code == DeviceModelProfileErrorCodes.NotOpened)
        {
            return PanelState.NotOpened;
        }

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

    // The busy flag holds from the click to the reload, so a double click opens one dialog.
    private async Task EditAsync()
    {
        if (busy || Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            DialogParameters<EditModelConnectionDialog> parameters = new()
            {
                { dialog => dialog.Record, Record },
                { dialog => dialog.Version, LoadedVersion },
            };

            IDialogReference dialog = await DialogService.ShowAsync<EditModelConnectionDialog>(
                Localizer.Text(DeviceModelProfileUiTexts.EditConnection),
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

    private async Task SetKeysAsync()
    {
        if (busy || Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            DialogParameters<SetDefaultKeysDialog> parameters = new()
            {
                { dialog => dialog.Id, Record.Id },
                { dialog => dialog.Version, LoadedVersion },
            };

            IDialogReference dialog = await DialogService.ShowAsync<SetDefaultKeysDialog>(
                Localizer.Text(DeviceModelProfileUiTexts.SetKeys),
                parameters,
                new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

            await dialog.Result;
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }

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
                    { password => password.ForModel, true },
                    { password => password.Version, LoadedVersion },
                },
                new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

            await dialog.Result;
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }

    private async Task ClearKeyAsync(DeviceKeyKind key)
    {
        if (busy)
        {
            return;
        }

        if (await DialogService.ConfirmDeleteAsync(
            Localizer,
            DeviceModelProfileUiTexts.ClearKeyConfirmTitle,
            DeviceModelProfileUiTexts.ClearKeyConfirm,
            confirmText: DeviceModelProfileUiTexts.Clear))
        {
            await ClearConfirmedAsync(id => new ClearDefaultKeyCommand(id, key), DeviceModelProfileUiTexts.KeyCleared);
        }
    }

    private async Task ClearPasswordAsync()
    {
        if (busy)
        {
            return;
        }

        if (await DialogService.ConfirmDeleteAsync(
            Localizer,
            DeviceProfileUiTexts.ClearPassword,
            DeviceModelProfileUiTexts.ClearPasswordConfirm,
            confirmText: DeviceModelProfileUiTexts.Clear))
        {
            await ClearConfirmedAsync(id => new ClearDefaultPasswordCommand(id), DeviceProfileUiTexts.PasswordCleared);
        }
    }

    // One write at the version this panel read, then the profile is read again either way: a stale answer means the record
    // moved on, and the next write must be sent at its new version.
    private async Task ClearConfirmedAsync<TResponse>(
        Func<DeviceModelProfileId, MediatR.IRequest<ErrorOr<TResponse>>> command, TextDefinition done)
    {
        if (Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            ErrorOr<Versioned<TResponse>> result = await Dispatcher.SendVersionedAsync(
                command(new DeviceModelProfileId(Record.Id)), LoadedVersion);

            if (result.IsError)
            {
                ErrorPresenter.Notify(result.Errors);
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

    /// <summary>The Set firmware connection dialog's parameters: the version's row, and the profile version this panel read.</summary>
    internal DialogParameters<SetFirmwareConnectionDialog> SetFirmwareParameters(FirmwareConnectionItem firmware) => new()
    {
        { dialog => dialog.ProfileId, Record!.Id },
        { dialog => dialog.FirmwareVersionId, firmware.FirmwareVersionId },
        { dialog => dialog.Current, firmware.ConnectionProfileId },
        { dialog => dialog.Version, LoadedVersion! },
    };

    private async Task SetFirmwareAsync(FirmwareConnectionItem firmware)
    {
        if (busy || Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            IDialogReference dialog = await DialogService.ShowAsync<SetFirmwareConnectionDialog>(
                Localizer.Text(DeviceModelProfileUiTexts.SetFirmwareConnectionTitle, new { firmware.Version }),
                SetFirmwareParameters(firmware),
                new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

            await dialog.Result;
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }

    // One write at the version this panel read, then the profile is read again either way, as after a key is cleared.
    private async Task ClearFirmwareAsync(FirmwareConnectionItem firmware)
    {
        if (busy || Record is null || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            ErrorOr<Versioned<ClearFirmwareConnectionCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new ClearFirmwareConnectionCommand(new DeviceModelProfileId(Record.Id), new FirmwareVersionReference(firmware.FirmwareVersionId)),
                LoadedVersion);

            if (result.IsError)
            {
                ErrorPresenter.Notify(result.Errors);
            }
            else
            {
                Snackbar.Add(Localizer.Text(DeviceModelProfileUiTexts.FirmwareConnectionCleared), Severity.Success);
            }
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }

    private Task HistoryAsync() =>
        DialogService.ShowInfoAsync(
            Localizer.Text(DeviceModelProfileUiTexts.History),
            () => Dispatcher.SendAsync(new GetDeviceModelProfileAuditQueryCommand(new DeviceModelProfileId(Record!.Id))),
            LoadedVersion);

    // The firmware page (the list, or its Create list) is the one place a list is read and edited.
    private static string ObjectListHref(FirmwareConnectionItem firmware) => $"/dc/firmware-versions/{firmware.FirmwareVersionId}/objects";

    private string ObjectListText(FirmwareConnectionItem firmware, int count) =>
        Localizer.Text(
            FirmwareObjectListUiTexts.CountAndSource,
            new
            {
                Count = Formatter.Number(count),
                Source = Localizer.Text(firmware.ObjectListSource == FirmwareObjectListSource.Promoted
                    ? FirmwareObjectListUiTexts.SourcePromotedShort
                    : FirmwareObjectListUiTexts.SourceManualShort),
            });

    private string KeyText(bool set) =>
        Localizer.Text(set ? DeviceProfileUiTexts.KeySet : DeviceProfileUiTexts.KeyNotSet);

    private bool SignsInWithPassword(DeviceModelProfileQueryResponse profile) =>
        Standards.Get(profile.Standard).SignIn == DeviceSignIn.Password;

    private string InheritText(DeviceModelProfileQueryResponse profile) =>
        Localizer.Text(
            SignsInWithPassword(profile) ? DeviceModelProfileUiTexts.InheritPassword : DeviceModelProfileUiTexts.Inherit,
            new
            {
                Inheriting = Formatter.Number(Loaded!.InheritingDeviceCount),
                Devices = Formatter.Number(profile.DeviceCount),
            });
}
