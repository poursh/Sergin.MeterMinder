using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The current-request card: "Queued" while the run has not written its request row, then the request's name, status, when it
/// was sent and how long the meter took, the answer read by <see cref="CosemResultFormatter"/>, the meter's error result or
/// the failure text (both through <see cref="CosemRequestText"/>, translated), and the raw answer. A run that ended without
/// writing its request shows <see cref="RunFailure"/> instead.
/// </summary>
public sealed partial class CosemRequestCard
{
    /// <summary>The request shown; null when none was sent yet.</summary>
    [Parameter]
    public CosemRequestItem? Item { get; set; }

    /// <summary>True from the send until the run writes its request row.</summary>
    [Parameter]
    public bool Queued { get; set; }

    /// <summary>Why the page's run ended without writing its request, translated; null otherwise.</summary>
    [Parameter]
    public string? RunFailure { get; set; }

    /// <summary>The viewer's time zone.</summary>
    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    private string LabelText => Item is null ? string.Empty : CosemRequestText.Label(Localizer, Item);

    private string StatusText => Item is null ? string.Empty : Localizer.Text(CosemUiTexts.StatusText(Item.Status));

    private Color StatusColor => Item?.Status switch
    {
        CosemRequestStatus.Succeeded => Color.Success,
        CosemRequestStatus.Pending or CosemRequestStatus.Claimed => Color.Info,
        CosemRequestStatus.Cancelled => Color.Default,
        _ => Color.Error,
    };

    private string TimingText
    {
        get
        {
            if (Item is null)
            {
                return string.Empty;
            }

            string sent = Localizer.Text(CosemUiTexts.Sent, new { Time = Time(Item.RequestedAtUtc) });

            return Item.CompletedAtUtc is { } completed
                ? sent + " · " + Localizer.Text(CosemUiTexts.Took, new
                {
                    Seconds = Formatter.Number((decimal)Math.Max(0, (completed - Item.RequestedAtUtc).TotalSeconds), 1),
                })
                : sent;
        }
    }

    private string? RefusalText => Item is null ? null : CosemRequestText.Refusal(Localizer, Item);

    private string? FailureText => Item is null ? null : CosemRequestText.Failure(Localizer, Item);

    private string? ResultText => Item is { Status: CosemRequestStatus.Succeeded, ResultXml: { } xml }
        ? CosemResultFormatter.Format(Item.CatalogEntry, xml, Localizer)
        : null;

    private string Time(DateTime utc) =>
        Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), TimeZone);
}
