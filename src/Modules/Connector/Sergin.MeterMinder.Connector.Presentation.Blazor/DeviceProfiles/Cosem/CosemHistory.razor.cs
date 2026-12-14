using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using MudBlazor;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>The history table: one page of the device's requests, newest first, with paging; a row's Result button opens its result.</summary>
public sealed partial class CosemHistory
{
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<CosemRequestItem> Items { get; set; } = [];

    [Parameter]
    public int TotalCount { get; set; }

    /// <summary>The 1-based page shown.</summary>
    [Parameter]
    public int Page { get; set; } = 1;

    [Parameter]
    public int PageSize { get; set; } = 50;

    /// <summary>The viewer's time zone.</summary>
    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Parameter]
    public EventCallback<CosemRequestItem> OnResult { get; set; }

    [Parameter]
    public EventCallback<int> OnPageChanged { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    private int PageCount => PageSize <= 0 ? 1 : (TotalCount + PageSize - 1) / PageSize;

    // A request still waiting for the meter has no result yet.
    private static bool Running(CosemRequestItem item) => item.Status is CosemRequestStatus.Pending or CosemRequestStatus.Claimed;

    // The row's operation color: Get reads, Set writes, Action invokes a method.
    private static string OperationColor(CosemOperation operation) => operation switch
    {
        CosemOperation.Get => "var(--mud-palette-primary)",
        CosemOperation.Set => "var(--mud-palette-warning)",
        CosemOperation.Action => "var(--mud-palette-tertiary)",
        _ => "var(--mud-palette-lines-default)",
    };

    // A light tint of the operation color, so the row stays readable in light and dark themes.
    private static string RowStyle(CosemOperation operation) =>
        $"background-color: color-mix(in srgb, {OperationColor(operation)} 10%, transparent);";

    // A solid stripe on the row's first cell repeats the operation color.
    private static string FirstCellStyle(CosemOperation operation) =>
        $"white-space: nowrap; border-left: 4px solid {OperationColor(operation)};";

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
