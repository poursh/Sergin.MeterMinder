using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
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

    private Task OpenAsync(CosemRequestItem item) => OnResult.InvokeAsync(item);

    private string Time(DateTime utc) =>
        Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), TimeZone);
}
