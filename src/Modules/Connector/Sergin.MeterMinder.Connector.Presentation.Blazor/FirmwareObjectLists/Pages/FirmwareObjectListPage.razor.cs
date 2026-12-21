using System.Globalization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Remove;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.MeterMinder.Connector.Presentation.Blazor.FirmwareObjectLists.Components;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Blazor.Modules;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;
using Sergin.SharedKernel.Presentation.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.FirmwareObjectLists.Pages;

/// <summary>
/// The object list of one firmware version (the route's id is DeviceManagement's id of the version, which is the list's id). It
/// reads the header (model, version, the counts of the devices that expect the version) and, when the version has a list, the list
/// at its row version. The reader needs <c>permission.cn.device-model-profiles.read</c>; the edits need
/// <c>permission.cn.firmware-object-lists.update</c> on any scope (lists are global). Every edit is sent at the version the page
/// read and the page reads again afterwards, however it ended, so the next one is sent at the current version. Clear and Delete ask
/// first; Remove is one row and does not. A version without a list offers Create list, which makes an empty list to fill by hand.
/// </summary>
public sealed partial class FirmwareObjectListPage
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
    // read only when the header says there is one.
    private async Task LoadAsync()
    {
        ErrorOr<FirmwareObjectListHeader> loaded = await Dispatcher.SendAsync(new GetFirmwareObjectListHeaderQueryCommand(Id));

        if (loaded.IsError)
        {
            header = null;
            list = null;
            listVersion = null;
            problem = ErrorPresenter.Present(loaded.FirstError);

            return;
        }

        problem = null;
        header = loaded.Value;
        canUpdate = await ScopeAuthorization.CurrentUserHoldsAnywhereAsync(FirmwareObjectListPermissions.Update);
        list = null;
        listVersion = null;

        if (!header.HasList)
        {
            return;
        }

        ErrorOr<Versioned<FirmwareObjectListResponse>> read =
            await Dispatcher.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(new FirmwareVersionReference(Id)));

        // A list deleted between the two reads is read as none.
        if (!read.IsError)
        {
            list = read.Value.Value;
            listVersion = read.Value.Version;
        }
    }

    private async Task ReloadAsync()
    {
        await LoadAsync();
        StateHasChanged();
    }

    /// <summary>Creates the empty list of the version.</summary>
    internal async Task CreateAsync()
    {
        if (busy)
        {
            return;
        }

        await RunAsync(
            () => Dispatcher.SendAsync(new CreateFirmwareObjectListCommand(new FirmwareVersionReference(Id), null)),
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

        await RunVersionedAsync(
            version => Dispatcher.SendVersionedAsync(new RemoveFirmwareObjectCommand(new FirmwareVersionReference(Id), row.ClassId, row.Obis), version),
            FirmwareObjectListUiTexts.ObjectRemoved);
    }

    /// <summary>Empties the list after the person confirms; the list stays.</summary>
    internal async Task ClearAsync()
    {
        if (busy || listVersion is null || list is null)
        {
            return;
        }

        if (!await DialogService.ConfirmDeleteAsync(
            Localizer,
            FirmwareObjectListUiTexts.ClearConfirmTitle,
            FirmwareObjectListUiTexts.ClearConfirm,
            new { Count = Formatter.Number(list.Objects.Count), header?.Version },
            FirmwareObjectListUiTexts.ClearList))
        {
            return;
        }

        await RunVersionedAsync(
            version => Dispatcher.SendVersionedAsync(new ClearFirmwareObjectListCommand(new FirmwareVersionReference(Id)), version),
            FirmwareObjectListUiTexts.Cleared);
    }

    /// <summary>Deletes the list after the person confirms: the version then has none.</summary>
    internal async Task DeleteListAsync()
    {
        if (busy || listVersion is null)
        {
            return;
        }

        if (!await DialogService.ConfirmDeleteAsync(
            Localizer,
            FirmwareObjectListUiTexts.DeleteConfirmTitle,
            FirmwareObjectListUiTexts.DeleteConfirm,
            new { header?.Version },
            FirmwareObjectListUiTexts.DeleteList))
        {
            return;
        }

        await RunVersionedAsync(
            version => Dispatcher.SendVersionedAsync(new DeleteFirmwareObjectListCommand(new FirmwareVersionReference(Id)), version),
            FirmwareObjectListUiTexts.Deleted);
    }

    private Task HistoryAsync() =>
        DialogService.ShowInfoAsync(
            Localizer.Text(FirmwareObjectListUiTexts.History),
            () => Dispatcher.SendAsync(new GetFirmwareObjectListAuditQueryCommand(new FirmwareVersionReference(Id))),
            listVersion);

    // The busy flag holds from the click to the reload, so a double click opens one dialog. The page reads again however the dialog
    // closed: the next edit must be sent at the version just read.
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

    private Task RunVersionedAsync<TResponse>(Func<RowVersion, Task<ErrorOr<Versioned<TResponse>>>> send, TextDefinition done) =>
        RunCoreAsync(async () => await send(listVersion!) is { IsError: true } failed ? failed.Errors : [], done);

    // One write, then the page reads again either way: a stale answer means the list moved on, and the next write must be sent at
    // its new version.
    private async Task RunCoreAsync(Func<Task<List<Error>>> send, TextDefinition done)
    {
        busy = true;

        try
        {
            List<Error> errors = await send();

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

    private string ClassText(ushort classId) => CosemUiTexts.ClassName(classId) is { } name
        ? $"{classId.ToString(CultureInfo.InvariantCulture)} {Localizer.Text(name)}"
        : Localizer.Text(CosemUiTexts.UnknownClass, new { ClassId = classId });

    private string SourceText(FirmwareObjectListResponse held) =>
        held is { Source: FirmwareObjectListSource.Promoted, PromotedFromDeviceText: { } device, PromotedReadAtUtc: { } readAt }
            ? Localizer.Text(FirmwareObjectListUiTexts.SourcePromoted, new { Device = device, Time = Time(readAt) })
            : Localizer.Text(FirmwareObjectListUiTexts.SourceManual);

    private string Time(DateTime utc) =>
        Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);
}
