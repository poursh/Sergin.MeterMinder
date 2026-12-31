using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The history table: one page of the device's requests, newest first, paged by MudTable's pager on the server; a row's
/// Result button opens its result. The page owns the rows: another page or page size asks it through <see cref="LoadPage"/>,
/// and rows it re-reads on its own (a run's progress) arrive as new <see cref="Items"/>, which the table shows again.
/// </summary>
public sealed partial class CosemHistory
{
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<CosemRequestItem> Items { get; set; } = [];

    /// <summary>The page size the table opens with.</summary>
    public const int DefaultPageSize = 10;

    [Parameter]
    public int TotalCount { get; set; }

    /// <summary>The requests take a slot of a gateway, the meter's or the device itself: a waiting one waits for that gateway.</summary>
    [Parameter]
    public bool ThroughGateway { get; set; }

    /// <summary>The viewer's time zone.</summary>
    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Parameter]
    public EventCallback<CosemRequestItem> OnResult { get; set; }

    /// <summary>Reads another page (1-based) of the given size and answers its rows and the total.</summary>
    [Parameter]
    [EditorRequired]
    public Func<int, int, Task<TableData<CosemRequestItem>>> LoadPage { get; set; } = default!;

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    // No more than GetCosemRequestsQueryCommandValidator.MaxPageSize (50).
    private readonly int[] pageSizes = [DefaultPageSize, 25, 50];

    [Inject]
    private MudLocalizer MudTexts { get; set; } = default!;

    private MudTable<CosemRequestItem>? table;

    // The rows the table shows and the page (1-based) and size it shows them for.
    private IReadOnlyList<CosemRequestItem>? shown;
    private int shownPage = 1;
    private int shownSize = DefaultPageSize;

    // A page asked of the page is under way: the rows it re-renders this with are that page's, already on their way.
    private bool loading;

    // MudTablePager has no localized default for this caption; it takes MudBlazor's own data-grid text.
    private string RowsPerPageText => MudTexts["MudDataGridPager_RowsPerPage"].Value;

    // The page re-read the rows on its own: the table shows them, on the page it is on.
    protected override async Task OnParametersSetAsync()
    {
        if (table is not null && !loading && !ReferenceEquals(Items, shown))
        {
            await table.ReloadServerData();
        }
    }

    private async Task<TableData<CosemRequestItem>> LoadAsync(TableState state, CancellationToken cancellationToken)
    {
        int page = state.Page + 1;
        if (page == shownPage && state.PageSize == shownSize)
        {
            shown = Items;

            return new TableData<CosemRequestItem> { Items = Items, TotalItems = TotalCount };
        }

        loading = true;
        try
        {
            TableData<CosemRequestItem> data = await LoadPage(page, state.PageSize);
            shown = data.Items as IReadOnlyList<CosemRequestItem>;
            shownPage = page;
            shownSize = state.PageSize;

            return data;
        }
        finally
        {
            loading = false;
        }
    }

    // A request still waiting for the meter has no result yet.
    private static bool Running(CosemRequestItem item) => item.Status is CosemRequestStatus.Pending or CosemRequestStatus.Claimed;

    // The same colors as the command buttons: Get primary, Set warning, Action error.
    private static Color OperationColor(CosemOperation operation) => operation switch
    {
        CosemOperation.Get => Color.Primary,
        CosemOperation.Set => Color.Warning,
        CosemOperation.Action => Color.Error,
        _ => Color.Default,
    };

    private static Color StatusColor(CosemRequestStatus status) => status switch
    {
        CosemRequestStatus.Pending => Color.Default,
        CosemRequestStatus.Claimed => Color.Info,
        CosemRequestStatus.Succeeded => Color.Success,
        CosemRequestStatus.Failed => Color.Error,
        CosemRequestStatus.Expired => Color.Warning,
        CosemRequestStatus.Cancelled => Color.Dark,
        _ => Color.Default,
    };

    private Task OpenAsync(CosemRequestItem item) => OnResult.InvokeAsync(item);

    private string Time(DateTime utc) =>
        Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), TimeZone);
}
