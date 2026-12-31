using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The editor that opens under a row for a command that needs a value or a confirmation: the clock date-time and deviation
/// (the deviation shows as a UTC offset while typed; Blue Book sign: UTC = local + deviation), a typed value checked with
/// <see cref="CosemTypedValue"/>, the raw XML of a free-form Set, a buffer's date range (From and To in <see cref="TimeZone"/>,
/// yesterday 00:00 to today 00:00 at first, sent in UTC), the number of its newest rows, a meter and the gateway's own times, or a
/// value with a shape (<see cref="CosemShapeEditor"/>). A command that asks first shows
/// what it asks (the catalog entry's own text with the value filled in, else the free-form text); Send is the confirmation. A
/// strong one waits until the device's name is typed. What was typed goes with the editor.
/// </summary>
public sealed partial class CosemRowEditor
{
    private const string ClockFormat = "yyyy-MM-dd HH:mm:ss";
    private const int MinDeviation = -720;
    private const int MaxDeviation = 840;
    private const string ClockPlaceholder = "2026-01-31 12:00:00";
    private const string RangeFormat = "yyyy-MM-dd HH:mm";
    private const string RangePlaceholder = "2026-01-31 00:00";
    private const int MaxRows = CosemAccessSelection.MaxEntries;

    private string? clockText = DateTime.UtcNow.ToString(ClockFormat, CultureInfo.InvariantCulture);
    private string? fromText;
    private string? toText;
    private int rows = CosemAccessSelection.DefaultLastRows;
    private int deviation;
    private bool notSpecified;
    private string? valueText;
    private string? meterText;
    private string? confirmedName;
    private JsonNode? shaped;
    private IReadOnlySet<string> shapeErrors = new HashSet<string>();

    [Parameter]
    [EditorRequired]
    public CosemRowCommand Command { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemObjectDefinition CosemObject { get; set; } = default!;

    /// <summary>The Blue Book data type of the attribute; the typed value is built as this type. Null for a method.</summary>
    [Parameter]
    public string? DataType { get; set; }

    /// <summary>The device's own name, typed to confirm a strong command; null when it has none, and then no such command can be sent.</summary>
    [Parameter]
    public string? DeviceName { get; set; }

    /// <summary>True while a send is under way: Send is disabled.</summary>
    [Parameter]
    public bool Busy { get; set; }

    /// <summary>The page's time zone: a date range is typed in it.</summary>
    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Parameter]
    public EventCallback<CosemRowSend> OnSend { get; set; }

    [Parameter]
    public EventCallback OnCancel { get; set; }

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    /// <summary>True when <paramref name="command"/> needs the editor: it takes a value, or the person must confirm it.</summary>
    public static bool Needed(CosemRowCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        return command.Confirm
            || command.Sends is CosemSendKind.ReadByDate or CosemSendKind.ReadLastRows or CosemSendKind.ReadByMeter
            || command.ValueKind is CosemValueKind.ClockValue or CosemValueKind.TypedValue or CosemValueKind.Shaped
            || IsFreeFormSet(command);
    }

    /// <summary>The button colour of a command: Get primary, Set warning, Run error.</summary>
    public static MudBlazor.Color ColorOf(CosemRowCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        return command.Operation switch
        {
            CosemOperation.Set => MudBlazor.Color.Warning,
            CosemOperation.Action => MudBlazor.Color.Error,
            _ => MudBlazor.Color.Primary,
        };
    }

    private static bool IsFreeFormSet(CosemRowCommand command) =>
        command is { Sends: CosemSendKind.FreeForm, Operation: CosemOperation.Set, ValueKind: CosemValueKind.None };

    // Null when there is nothing to enter.
    private CosemShape? Shape => Command is { ValueKind: CosemValueKind.Shaped, Shape: { } shape and not (CosemNull or CosemEmptyArray) } ? shape : null;

    private bool TakesXml => IsFreeFormSet(Command);

    private bool ClockValid => TryClock(out _);

    private ErrorOr<string> Typed => CosemTypedValue.ToXml(DataType ?? string.Empty, valueText ?? string.Empty);

    private bool TypedValid => !Typed.IsError;

    private string? TypedError => Typed.IsError ? Localizer.Text(DeviceProfileTexts.CosemValueFormat, new { DataType }) : null;

    private bool FromValid => TryUtc(fromText, out _);

    // The range is checked as the server checks it, in UTC: From before To, at most MaxRangeDays apart.
    private bool RangeValid => Range() is not null;

    private string? ToError
    {
        get
        {
            if (!TryUtc(toText, out _))
            {
                return Localizer.Text(CosemUiTexts.RangeFormat);
            }

            return FromValid && !RangeValid ? Localizer.Text(CosemUiTexts.RangeOrder) : null;
        }
    }

    private bool MeterValid => TryTime(RangePlaceholder, out DateTime time) && CosemAccessSelection.IsValid(new CosemMeterSelection(meterText?.Trim() ?? string.Empty, time, time.AddDays(1)));

    private string? MeterToError
    {
        get
        {
            if (!TryTime(toText, out DateTime to))
            {
                return Localizer.Text(CosemUiTexts.RangeFormat);
            }

            return TryTime(fromText, out DateTime from) && (from >= to || to - from > TimeSpan.FromDays(CosemAccessSelection.MaxRangeDays))
                ? Localizer.Text(CosemUiTexts.RangeOrder)
                : null;
        }
    }

    private bool Confirmed => !Command.Strong || DeviceName is { } name && string.Equals(confirmedName?.Trim(), name, StringComparison.Ordinal);

    private bool CanSend => Confirmed && ValueReady;

    private bool ValueReady => Command.Sends switch
    {
        CosemSendKind.ReadByMeter => MeterRange() is not null,
        CosemSendKind.ReadByDate => RangeValid,
        CosemSendKind.ReadLastRows => rows is >= 1 and <= MaxRows,
        _ => Command.ValueKind switch
        {
            CosemValueKind.ClockValue => ClockValid,
            CosemValueKind.TypedValue => TypedValid,
            CosemValueKind.Shaped => shapeErrors.Count == 0,
            _ => !TakesXml || !string.IsNullOrWhiteSpace(valueText),
        },
    };

    private string? DeviationText => notSpecified
        ? null
        : Localizer.Text(CosemUiTexts.DeviationOffset, new
        {
            Deviation = CosemResultFormatter.Deviation(deviation),
            Offset = CosemResultFormatter.Offset(deviation),
        });

    private string? ConfirmText
    {
        get
        {
            if (!Command.Confirm)
            {
                return null;
            }

            if (Command.CatalogEntry is { } key && Command.Sends != CosemSendKind.FreeForm && Names.EntryConfirm(key) is { } confirm)
            {
                return Localizer.Text(confirm, new { Value = EnteredValue() });
            }

            string request = Command.Sends == CosemSendKind.FreeForm || Command.CatalogEntry is null
                ? CosemRequestText.FreeForm(Localizer, Command.Operation, CosemObject.ClassId, CosemObject.Obis, Command.Index)
                : EntryLabel(Command.CatalogEntry);

            return Localizer.Text(CosemUiTexts.FreeFormConfirm, new { Request = request });
        }
    }

    protected override void OnInitialized()
    {
        // Yesterday 00:00 to today 00:00, in the page's time zone.
        DateTime today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZone).Date;
        fromText = today.AddDays(-1).ToString(RangeFormat, CultureInfo.InvariantCulture);
        toText = today.ToString(RangeFormat, CultureInfo.InvariantCulture);

        if (Shape is { } shape)
        {
            SetShaped(CosemShapeEditor.Start(shape));
        }
    }

    private void SetShaped(JsonNode? value)
    {
        shaped = value;
        shapeErrors = CosemShapeEditor.ErrorsOf(Shape!, value);
    }

    private string EntryLabel(string key) => Names.EntryLabel(key) is { } label ? Localizer.Text(label) : key;

    private bool TryClock(out DateTime value) =>
        DateTime.TryParseExact(clockText?.Trim(), ClockFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    private static bool TryTime(string? text, out DateTime time) =>
        DateTime.TryParseExact(text?.Trim(), RangeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    // The gateway's own times, sent as typed. The range is the server's rule too.
    private CosemMeterSelection? MeterRange() =>
        TryTime(fromText, out DateTime from) && TryTime(toText, out DateTime to) && new CosemMeterSelection(meterText?.Trim() ?? string.Empty, from, to) is var selection
        && CosemAccessSelection.IsValid(selection)
            ? selection
            : null;

    // A From or To typed in the page's time zone, in UTC; false for a text that does not read or a time the zone skips.
    private bool TryUtc(string? text, out DateTime utc)
    {
        utc = default;
        if (!TryTime(text, out DateTime local) || TimeZone.IsInvalidTime(local))
        {
            return false;
        }

        utc = TimeZoneInfo.ConvertTimeToUtc(local, TimeZone);
        return true;
    }

    private CosemSelection? Range()
    {
        if (!TryUtc(fromText, out DateTime from) || !TryUtc(toText, out DateTime to)
            || from >= to || to - from > TimeSpan.FromDays(CosemAccessSelection.MaxRangeDays))
        {
            return null;
        }

        return CosemSelection.ByRange(from, to);
    }

    // The entered value as the confirmation shows it, filled into the entry's {Value} placeholder.
    private string EnteredValue()
    {
        if (Command.ValueKind == CosemValueKind.ClockValue && TryClock(out DateTime local))
        {
            string deviationText = notSpecified
                ? Localizer.Text(CosemUiTexts.DeviationNotSpecified)
                : Localizer.Text(CosemUiTexts.DeviationOffset, new
                {
                    Deviation = CosemResultFormatter.Deviation(deviation),
                    Offset = CosemResultFormatter.Offset(deviation),
                });

            return local.ToString(ClockFormat, CultureInfo.InvariantCulture) + " " + deviationText;
        }

        return Command.ValueKind == CosemValueKind.TypedValue ? valueText?.Trim() ?? string.Empty : string.Empty;
    }

    private async Task SendAsync()
    {
        if (Busy || !CanSend)
        {
            return;
        }

        if (Command.Sends is CosemSendKind.ReadByDate or CosemSendKind.ReadLastRows)
        {
            await OnSend.InvokeAsync(Command.Sends == CosemSendKind.ReadByDate
                ? new CosemRowSend(Command, CosemObject, null, null, Selection: Range())
                : new CosemRowSend(Command, CosemObject, null, null, Rows: rows));
            return;
        }

        if (Command.Sends == CosemSendKind.ReadByMeter)
        {
            await OnSend.InvokeAsync(new CosemRowSend(Command, CosemObject, null, null, MeterSelection: MeterRange()));
            return;
        }

        CosemClockValue? clock = null;
        string? value = null;

        switch (Command.ValueKind)
        {
            case CosemValueKind.ClockValue when TryClock(out DateTime local):
                clock = new CosemClockValue(local, notSpecified ? null : (short)Math.Clamp(deviation, MinDeviation, MaxDeviation));
                break;
            case CosemValueKind.TypedValue:
                // A curated entry takes the text and builds the value itself; a free-form request sends the built element.
                value = Command.Sends == CosemSendKind.FreeForm ? Typed.Value : valueText?.Trim();
                break;
            case CosemValueKind.Shaped:
                value = shaped?.ToJsonString();
                break;
            default:
                value = TakesXml ? valueText?.Trim() : null;
                break;
        }

        await OnSend.InvokeAsync(new CosemRowSend(Command, CosemObject, value, clock, ConfirmedName: Command.Strong ? DeviceName : null));
    }
}
