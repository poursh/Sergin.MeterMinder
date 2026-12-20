using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Manufacturers.DeviceModels.Components;

/// <summary>
/// The Firmware versions panel on a device model's page (panel key <c>dm.device-model</c>): the model's versions, newest
/// first, and Add, Edit and Remove for a reader who may update manufacturers. A firmware version is written through its
/// manufacturer, so every write is sent at the manufacturer's version, read again whenever the page's generation moves and
/// after every write; a version a device still expects cannot be removed.
/// </summary>
public sealed partial class FirmwareVersionsPanel
{
    private PanelState state = PanelState.Loading;
    private SerginProblem? problem;
    private (Guid RecordId, int Generation)? loadedFor;
    private IReadOnlyList<FirmwareVersionListItem> versions = [];
    private bool canUpdate;
    private bool busy;

    private enum PanelState
    {
        Loading,
        Hidden,
        Failed,
        Loaded,
    }

    /// <summary>The page's record (the device model's id), its manufacturer's id as the parent, and the generation.</summary>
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

    /// <summary>The version of the manufacturer as last read: what a write sent from here is checked against.</summary>
    internal RowVersion? LoadedVersion { get; private set; }

    private ManufacturerId? ManufacturerId => Context.ParentId is { } parent ? new ManufacturerId(parent) : null;

    private DeviceModelInternalId ModelId => new(Context.RecordId);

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
        if (ManufacturerId is not { } manufacturer)
        {
            state = PanelState.Hidden;

            return;
        }

        ErrorOr<IReadOnlyList<FirmwareVersionListItem>> list =
            await Dispatcher.SendAsync(new GetFirmwareVersionListQueryCommand(manufacturer, ModelId));

        if (list.IsError)
        {
            versions = [];
            state = StateOf(list.FirstError);

            return;
        }

        ErrorOr<Versioned<ManufacturerQueryResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetManufacturerByIdQueryCommand(manufacturer));
        LoadedVersion = current.IsError ? null : current.Value.Version;
        versions = list.Value;
        canUpdate = LoadedVersion is not null && await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(ManufacturerPermissions.Update);
        state = PanelState.Loaded;
    }

    // An error's own description is plain English and never shown. A caller without the read right, or a model that does not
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

    private string DateText(FirmwareVersionListItem item) =>
        item.ReleaseDate is { } date
            ? Formatter.Date(new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), TimeZoneInfo.Utc)
            : Localizer.Text(FirmwareVersionUiTexts.NoReleaseDate);

    private Task AddAsync() => ShowDialogAsync(null, FirmwareVersionUiTexts.Add);

    private Task EditAsync(FirmwareVersionListItem item) => ShowDialogAsync(item, FirmwareVersionUiTexts.EditTitle);

    // The busy flag holds from the click to the reload, so a double click opens one dialog.
    private async Task ShowDialogAsync(FirmwareVersionListItem? item, TextDefinition title)
    {
        if (busy || ManufacturerId is not { } manufacturer || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            DialogParameters<FirmwareVersionDialog> parameters = new()
            {
                { dialog => dialog.ManufacturerId, manufacturer },
                { dialog => dialog.DeviceModelId, ModelId },
                { dialog => dialog.Record, item },
                { dialog => dialog.ManufacturerVersion, LoadedVersion },
            };

            IDialogReference dialog = await DialogService.ShowAsync<FirmwareVersionDialog>(
                Localizer.Text(title),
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

    private async Task RemoveAsync(FirmwareVersionListItem item)
    {
        if (busy || item.DevicesExpecting > 0)
        {
            return;
        }

        if (!await DialogService.ConfirmDeleteAsync(
            Localizer,
            FirmwareVersionUiTexts.RemoveTitle,
            FirmwareVersionUiTexts.RemoveConfirm,
            new { item.Version },
            CommonTexts.Remove))
        {
            return;
        }

        await RemoveConfirmedAsync(item);
    }

    // One write at the version this panel read, then everything is read again either way: a stale answer means the manufacturer
    // moved on, and the next write must be sent at its new version.
    private async Task RemoveConfirmedAsync(FirmwareVersionListItem item)
    {
        if (ManufacturerId is not { } manufacturer || LoadedVersion is null)
        {
            return;
        }

        busy = true;

        try
        {
            ErrorOr<Versioned<RemoveFirmwareVersionCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new RemoveFirmwareVersionCommand(manufacturer, ModelId, new FirmwareVersionId(item.Id)), LoadedVersion);

            if (result.IsError)
            {
                ErrorPresenter.Notify(result.Errors);
            }
            else
            {
                Snackbar.Add(Localizer.Text(FirmwareVersionUiTexts.Removed), Severity.Success);
            }
        }
        finally
        {
            busy = false;
        }

        await ReloadAsync();
    }
}
