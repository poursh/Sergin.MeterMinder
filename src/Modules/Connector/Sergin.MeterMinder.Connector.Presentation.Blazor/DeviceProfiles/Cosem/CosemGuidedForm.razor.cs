using Sergin.SharedKernel.Application.Commands.Types;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The guided tab: the catalog entries the person may send (the page filters them by permission), one chosen at a time. A Get
/// sends <see cref="ReadCosemObjectCommand"/>; a Set or Action sends <see cref="WriteCosemObjectCommand"/>, with the entered
/// clock value for an entry that takes one. The deviation field shows what it means as a UTC offset while it is typed
/// (Blue Book sign: UTC = local + deviation, so −210 is UTC+03:30). An entry flagged Confirm asks first, in its own words.
/// </summary>
public sealed partial class CosemGuidedForm
{
    private const string ClockFormat = "yyyy-MM-dd HH:mm:ss";
    private const int MinDeviation = -720;
    private const int MaxDeviation = 840;

    private const string ClockPlaceholder = "2026-01-31 12:00:00";

    private string? selectedKey;
    private string? clockText = DateTime.UtcNow.ToString(ClockFormat, CultureInfo.InvariantCulture);
    private int deviation;
    private bool notSpecified;

    /// <summary>The entries offered, in catalog order.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<CosemCatalogEntry> Entries { get; set; } = [];

    /// <summary>True while the page sends: Send is disabled.</summary>
    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public EventCallback<CosemSend> OnSend { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private CosemCatalogEntry? Selected => Entries.FirstOrDefault(entry => entry.Key == selectedKey);

    private bool ClockValid => TryClock(out _);

    private bool CanSend => !Busy && Selected is { } entry && (entry.ValueKind != CosemValueKind.ClockValue || ClockValid);

    private string? DeviationText => notSpecified
        ? null
        : Localizer.Text(CosemUiTexts.DeviationOffset, new
        {
            Deviation = CosemResultFormatter.Deviation(deviation),
            Offset = CosemResultFormatter.Offset(deviation),
        });

    protected override void OnParametersSet()
    {
        if (Selected is null)
        {
            selectedKey = Entries.Count > 0 ? Entries[0].Key : null;
        }
    }

    private void Select(string? key) => selectedKey = key;

    private string EntryText(CosemCatalogEntry entry) =>
        CosemUiTexts.EntryLabel(entry.Key) is { } label ? Localizer.Text(label) : entry.Key;

    private bool TryClock(out DateTime value) =>
        DateTime.TryParseExact(clockText?.Trim(), ClockFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    private async Task SendAsync()
    {
        if (!CanSend || Selected is not { } entry)
        {
            return;
        }

        var target = new DeviceProfileId(Guid.Empty);
        CosemClockValue? clock = null;

        if (entry.ValueKind == CosemValueKind.ClockValue && TryClock(out DateTime local))
        {
            clock = new CosemClockValue(local, notSpecified ? null : (short)Math.Clamp(deviation, MinDeviation, MaxDeviation));
        }

        ITaskCommand template = entry.Operation == CosemOperation.Get
            ? new ReadCosemObjectCommand(target, entry.Key)
            : new WriteCosemObjectCommand(target, entry.Key, clock);

        await OnSend.InvokeAsync(new CosemSend(template, entry.Confirm ? Confirm(entry, clock) : null));
    }

    private string Confirm(CosemCatalogEntry entry, CosemClockValue? clock)
    {
        if (CosemUiTexts.EntryConfirm(entry.Key) is not { } confirm)
        {
            return Localizer.Text(CosemUiTexts.FreeFormConfirm, new { Request = EntryText(entry) });
        }

        string value = string.Empty;
        if (clock is not null)
        {
            string deviationText = clock.DeviationMinutes is { } minutes
                ? Localizer.Text(CosemUiTexts.DeviationOffset, new
                {
                    Deviation = CosemResultFormatter.Deviation(minutes),
                    Offset = CosemResultFormatter.Offset(minutes),
                })
                : Localizer.Text(CosemUiTexts.DeviationNotSpecified);
            value = clock.DateTime.ToString(ClockFormat, CultureInfo.InvariantCulture) + " " + deviationText;
        }

        return Localizer.Text(confirm, new { Value = value });
    }
}
