using System.Globalization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Remove;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists.Components;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.Modules;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists.Pages;

/// <summary>
/// The object list of one firmware version (the route's id is DeviceManagement's id of the version, which is the list's id). It
/// reads the header (model, version, the counts of the devices that expect the version) and, when the version has a list, the list
/// at its row version. The reader needs <c>permission.dc.device-model-profiles.read</c>; the edits need
/// <c>permission.dc.firmware-object-lists.update</c> on any scope (lists are global). Every edit is sent at the version the page
/// read and the page reads again afterwards, however it ended, so the next one is sent at the current version. Clear and Delete ask
/// first; Remove is one row and does not. A version without a list offers Create list, which makes an empty list to fill by hand, and,
/// when the model's device standard lists objects, a list that starts with those.
/// </summary>
public sealed partial class FirmwareObjectListPage : IDisposable
{
    private const string ManufacturersPath = "/dm/manufacturers";

    private Guid? loadedFor;
    private FirmwareObjectListHeader? header;
    private FirmwareObjectListResponse? list;
    private RowVersion? listVersion;
    private SerginProblem? problem;
    private TimeZoneInfo timeZone = TimeZoneInfo.Utc;
    private bool canUpdate;
    private bool busy;
    private bool disposed;
    private int loadToken;

    /// <summary>DeviceManagement's id of the firmware version.</summary>
    [Parameter]
    public Guid Id { get; set; }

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
    private SerginUiModuleCatalog Modules { get; set; } = default!;

    [Inject]
    private DeviceStandardRegistry Standards { get; set; } = default!;

    [Inject]
    private TextCatalog Texts { get; set; } = default!;

    /// <summary>The filter box: part of a class's id or name, or of an OBIS code.</summary>
    internal string? Filter { get; set; }

    // The model's own page (DeviceManagement's route; this module does not reference that one) when the copy knows the model's
    // manufacturer, else the model's name alone.
    private IReadOnlyList<SerginBreadcrumb> Trail
    {
        get
        {
            List<SerginBreadcrumb> steps = [];

            if (header is { ModelName: { } name } known)
            {
                if (known.ManufacturerId is { } manufacturer)
                {
                    steps.AddRange(Modules.NavItems
                        .Where(item => string.Equals(item.Href, ManufacturersPath, StringComparison.OrdinalIgnoreCase))
                        .Take(1)
                        .Select(SerginBreadcrumb.Of));
                    steps.Add(SerginBreadcrumb.Data(name, $"{ManufacturersPath}/{manufacturer}/models/{known.DeviceModelId}"));
                }
                else
                {
                    steps.Add(SerginBreadcrumb.Data(name));
                }
            }

            steps.Add(new SerginBreadcrumb(FirmwareObjectListUiTexts.Title));

            return steps;
        }
    }

    private CosemNames Names =>
        new(Texts, header?.Standard is { } code && Standards.TryGet(new DeviceStandardCode(code), out IDeviceStandard? standard) ? standard : null);

    // Sorted by class, then OBIS code, as the list is read; the filter keeps the rows whose class id or name, or OBIS code, hold it.
    private IReadOnlyList<CosemObjectRow> Rows => list is null || string.IsNullOrWhiteSpace(Filter)
        ? list?.Objects ?? []
        : [.. list.Objects.Where(Matches)];

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        if (loadedFor == Id)
        {
            return;
        }

        loadedFor = Id;
        Filter = null;
        await LoadAsync();
    }

    // The viewer's zone is asked of the browser after the first render: JS interop is not available while prerendering, where
    // times show in UTC.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            timeZone = await TimeZones.GetTimeZoneAsync();
            StateHasChanged();
        }
    }

    // The header first: not found for a version the Connector has no live copy of, forbidden without the read right. The list is
    // read only when the header says there is one. Everything is read for the id this load started with and shown together at the
    // end; a load that is no longer the latest (another route id, a Reload) or that finds the page disposed shows nothing.
    private async Task LoadAsync()
    {
        int mine = ++loadToken;
        Guid id = Id;
        ErrorOr<FirmwareObjectListHeader> loaded = await Dispatcher.SendAsync(new GetFirmwareObjectListHeaderQueryCommand(id));

        if (Superseded(mine))
        {
            return;
        }

        if (loaded.IsError)
        {
            header = null;
            list = null;
            listVersion = null;
            problem = ErrorPresenter.Present(loaded.FirstError);

            return;
        }

        bool update = await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(FirmwareObjectListPermissions.Update);

        if (Superseded(mine))
        {
            return;
        }

        FirmwareObjectListResponse? readList = null;
        RowVersion? readVersion = null;

        if (loaded.Value.HasList)
        {
            ErrorOr<Versioned<FirmwareObjectListResponse>> read =
                await Dispatcher.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(new FirmwareVersionReference(id)));

            if (Superseded(mine))
            {
                return;
            }

            // A list deleted between the two reads is read as none.
            if (!read.IsError)
            {
                readList = read.Value.Value;
                readVersion = read.Value.Version;
            }
        }

        problem = null;
        header = loaded.Value;
        canUpdate = update;
        list = readList;
        listVersion = readVersion;
    }

    private bool Superseded(int load) => disposed || load != loadToken;

    // Not during an edit: the edit reads again itself when it ends, and a read in between could show a list the person's
    // confirm was not about.
    private async Task ReloadAsync()
    {
        if (busy || disposed)
        {
            return;
        }

        await LoadAsync();

        if (!disposed)
        {
            StateHasChanged();
        }
    }

    /// <inheritdoc />
    public void Dispose() => disposed = true;

    /// <summary>Creates the empty list of the version.</summary>
    internal Task CreateAsync() => CreateAsync(fromStandard: false);

    /// <summary>Creates the list with every object the model's device standard lists.</summary>
    internal Task CreateFromStandardAsync() => CreateAsync(fromStandard: true);

    private async Task CreateAsync(bool fromStandard)
    {
        if (busy)
        {
            return;
        }

        Guid id = Id;

        await RunAsync(
            () => Dispatcher.SendAsync(new CreateFirmwareObjectListCommand(new FirmwareVersionReference(id), null, fromStandard)),
            FirmwareObjectListUiTexts.Created);
    }

    /// <summary>Opens the dialog that adds an object.</summary>
    internal async Task AddAsync()
    {
        if (busy || listVersion is null)
        {
            return;
        }

        await ShowDialogAsync(FirmwareObjectListUiTexts.AddTitle, null, new { });
    }

    /// <summary>Opens the dialog that changes the version of <paramref name="row"/>.</summary>
    internal async Task ChangeVersionAsync(CosemObjectRow row)
    {
        if (busy || listVersion is null)
        {
            return;
        }

        await ShowDialogAsync(FirmwareObjectListUiTexts.ChangeVersionTitle, row, new { row.Obis });
    }

    /// <summary>Removes <paramref name="row"/> from the list, at the version this page read.</summary>
    internal async Task RemoveAsync(CosemObjectRow row)
    {
        if (busy || listVersion is null)
        {
            return;
        }

        Guid id = Id;
        RowVersion version = listVersion;

        await RunVersionedAsync(
            () => Dispatcher.SendVersionedAsync(new RemoveFirmwareObjectCommand(new FirmwareVersionReference(id), row.ClassId, row.Obis), version),
            FirmwareObjectListUiTexts.ObjectRemoved);
    }

    /// <summary>Empties the list after the person confirms; the list stays.</summary>
    internal async Task ClearAsync()
    {
        if (busy || listVersion is null || list is null)
        {
            return;
        }

        // What the person is shown is what is sent: the version and count are taken before the question, and the write is sent
        // at that version. If the list moved on while the question was open the write is refused as stale, nothing changes, and
        // the page reads the list again.
        Guid id = Id;
        RowVersion version = listVersion;
        object arguments = new { Count = Formatter.Number(list.Objects.Count), header?.Version };

        busy = true;

        try
        {
            bool confirmed = await DialogService.ConfirmDeleteAsync(
                Localizer, FirmwareObjectListUiTexts.ClearConfirmTitle, FirmwareObjectListUiTexts.ClearConfirm, arguments, FirmwareObjectListUiTexts.ClearList);

            if (!confirmed || disposed)
            {
                return;
            }
        }
        finally
        {
            busy = false;
        }

        await RunVersionedAsync(
            () => Dispatcher.SendVersionedAsync(new ClearFirmwareObjectListCommand(new FirmwareVersionReference(id)), version),
            FirmwareObjectListUiTexts.Cleared);
    }

    /// <summary>Deletes the list after the person confirms: the version then has none.</summary>
    internal async Task DeleteListAsync()
    {
        if (busy || listVersion is null)
        {
            return;
        }

        Guid id = Id;
        RowVersion version = listVersion;
        object arguments = new { header?.Version };

        busy = true;

        try
        {
            bool confirmed = await DialogService.ConfirmDeleteAsync(
                Localizer, FirmwareObjectListUiTexts.DeleteConfirmTitle, FirmwareObjectListUiTexts.DeleteConfirm, arguments, FirmwareObjectListUiTexts.DeleteList);

            if (!confirmed || disposed)
            {
                return;
            }
        }
        finally
        {
            busy = false;
        }

        await RunVersionedAsync(
            () => Dispatcher.SendVersionedAsync(new DeleteFirmwareObjectListCommand(new FirmwareVersionReference(id)), version),
            FirmwareObjectListUiTexts.Deleted);
    }

    private Task HistoryAsync() =>
        DialogService.ShowInfoAsync(
            Localizer.Text(FirmwareObjectListUiTexts.History),
            () => Dispatcher.SendAsync(new GetFirmwareObjectListAuditQueryCommand(new FirmwareVersionReference(Id))),
            listVersion);

    // The busy flag holds from the click to the reload, so a double click opens one dialog. The dialog is given the version the
    // page holds now. The page reads again however the dialog closed: the next edit must be sent at the version just read.
    private async Task ShowDialogAsync(TextDefinition title, CosemObjectRow? existing, object titleArguments)
    {
        busy = true;

        try
        {
            DialogParameters<FirmwareObjectDialog> parameters = new()
            {
                { dialog => dialog.FirmwareVersionId, Id },
                { dialog => dialog.Existing, existing },
                { dialog => dialog.Version, listVersion! },
            };

            IDialogReference dialog = await DialogService.ShowAsync<FirmwareObjectDialog>(
                Localizer.Text(title, titleArguments),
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

    private Task RunAsync<TResponse>(Func<Task<ErrorOr<TResponse>>> send, TextDefinition done) =>
        RunCoreAsync(async () => await send() is { IsError: true } failed ? failed.Errors : [], done);

    private Task RunVersionedAsync<TResponse>(Func<Task<ErrorOr<Versioned<TResponse>>>> send, TextDefinition done) =>
        RunCoreAsync(async () => await send() is { IsError: true } failed ? failed.Errors : [], done);

    // One write, then the page reads again either way: a stale answer ("Changed meanwhile: the record changed after it was
    // loaded. Reload it and try again.", the presenter's text, in a snackbar) means the list moved on, and the page shows its
    // new state so the next write is sent at its new version. Nothing is shown or read on a page that was disposed meanwhile.
    private async Task RunCoreAsync(Func<Task<List<Error>>> send, TextDefinition done)
    {
        busy = true;

        try
        {
            List<Error> errors = await send();

            if (disposed)
            {
                return;
            }

            if (errors.Count > 0)
            {
                ErrorPresenter.Notify(errors);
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

    private bool Matches(CosemObjectRow row)
    {
        string term = Filter!.Trim();

        return row.Obis.Contains(term, StringComparison.OrdinalIgnoreCase)
            || ClassText(row.ClassId).Contains(term, StringComparison.CurrentCultureIgnoreCase);
    }

    private string ClassText(ushort classId) => Names.ClassName(classId) is { } name
        ? $"{classId.ToString(CultureInfo.InvariantCulture)} {Localizer.Text(name)}"
        : Localizer.Text(CosemUiTexts.UnknownClass, new { ClassId = classId });

    private string SourceText(FirmwareObjectListResponse held) =>
        held is { Source: FirmwareObjectListSource.Promoted, PromotedFromDeviceText: { } device, PromotedReadAtUtc: { } readAt }
            ? Localizer.Text(FirmwareObjectListUiTexts.SourcePromoted, new { Device = device, Time = Time(readAt) })
            : Localizer.Text(FirmwareObjectListUiTexts.SourceManual);

    private string Time(DateTime utc) =>
        Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);
}
