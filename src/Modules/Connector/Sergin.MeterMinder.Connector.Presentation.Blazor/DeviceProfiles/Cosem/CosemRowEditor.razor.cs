using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The editor that opens under a row for a command that needs a value or a confirmation: the clock date-time and deviation
/// (the deviation shows as a UTC offset while typed; Blue Book sign: UTC = local + deviation), a typed value checked with
/// <see cref="CosemTypedValue"/>, or the raw XML of a free-form Set. A command that asks first shows what it asks (the
/// catalog entry's own text with the value filled in, else the free-form text); Send is the confirmation.
/// </summary>
public sealed partial class CosemRowEditor
{
    private const string ClockFormat = "yyyy-MM-dd HH:mm:ss";
    private const int MinDeviation = -720;
    private const int MaxDeviation = 840;
    private const string ClockPlaceholder = "2026-01-31 12:00:00";

    private string? clockText = DateTime.UtcNow.ToString(ClockFormat, CultureInfo.InvariantCulture);
    private int deviation;
    private bool notSpecified;
    private string? valueText;

    [Parameter]
    [EditorRequired]
    public CosemRowCommand Command { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemObjectDefinition CosemObject { get; set; } = default!;

    /// <summary>The Blue Book data type of the attribute; the typed value is built as this type. Null for a method.</summary>
    [Parameter]
    public string? DataType { get; set; }

    /// <summary>True while a send is under way: Send is disabled.</summary>
    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public EventCallback<CosemRowSend> OnSend { get; set; }

    [Parameter]
    public EventCallback OnCancel { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    /// <summary>True when <paramref name="command"/> needs the editor: it takes a value, or the person must confirm it.</summary>
    public static bool Needed(CosemRowCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        return command.Confirm
            || command.ValueKind is CosemValueKind.ClockValue or CosemValueKind.TypedValue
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

    private bool TakesXml => IsFreeFormSet(Command);

    private bool ClockValid => TryClock(out _);

    private ErrorOr<string> Typed => CosemTypedValue.ToXml(DataType ?? string.Empty, valueText ?? string.Empty);

    private bool TypedValid => !Typed.IsError;

    private string? TypedError => Typed.IsError ? Localizer.Text(DeviceProfileTexts.CosemValueFormat, new { DataType }) : null;

    private bool CanSend => Command.ValueKind switch
    {
        CosemValueKind.ClockValue => ClockValid,
        CosemValueKind.TypedValue => TypedValid,
        _ => !TakesXml || !string.IsNullOrWhiteSpace(valueText),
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

            if (Command.CatalogEntry is { } key && Command.Sends != CosemSendKind.FreeForm && CosemUiTexts.EntryConfirm(key) is { } confirm)
            {
                return Localizer.Text(confirm, new { Value = EnteredValue() });
            }

            string request = Command.Sends == CosemSendKind.FreeForm || Command.CatalogEntry is null
                ? CosemRequestText.FreeForm(Localizer, Command.Operation, CosemObject.ClassId, CosemObject.Obis, Command.Index)
                : EntryLabel(Command.CatalogEntry);

            return Localizer.Text(CosemUiTexts.FreeFormConfirm, new { Request = request });
        }
    }

    private string EntryLabel(string key) => CosemUiTexts.EntryLabel(key) is { } label ? Localizer.Text(label) : key;

    private bool TryClock(out DateTime value) =>
        DateTime.TryParseExact(clockText?.Trim(), ClockFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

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
            default:
                value = TakesXml ? valueText?.Trim() : null;
                break;
        }

        await OnSend.InvokeAsync(new CosemRowSend(Command, CosemObject, value, clock));
    }
}
