using System.Globalization;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The panel above the COSEM page's tree: how the objects the meter listed compare with the list of the firmware the device
/// expects. It opens on a difference and stays closed on a match; the person's own toggling holds until the state changes.
/// With nothing to compare it says why instead.
/// </summary>
public sealed partial class CosemDifferences
{
    private bool open;
    private ObjectListState? shown;

    /// <summary>The comparison to show.</summary>
    [Parameter]
    [EditorRequired]
    public ObjectListComparison Comparison { get; set; } = default!;

    /// <summary>The expected firmware's version text; null when it has none.</summary>
    [Parameter]
    public string? Version { get; set; }

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private string Title => Localizer.Text(
        Comparison.State == ObjectListState.Differs ? CosemUiTexts.DiffersTitle : CosemUiTexts.MatchesTitle, new { Version });

    private IEnumerable<DifferenceRow> Rows =>
    [
        .. Comparison.Missing.Select(row => Row(CosemUiTexts.GroupMissing, row.ClassId, row.Obis, Number(row.Version), null)),
        .. Comparison.Extra.Select(row => Row(CosemUiTexts.GroupExtra, row.ClassId, row.Obis, null, Number(row.Version))),
        .. Comparison.OtherVersion.Select(row => Row(
            CosemUiTexts.GroupOtherVersion, row.ClassId, row.Obis, Number(row.FirmwareVersion), Number(row.DeviceVersion),
            new { Firmware = Number(row.FirmwareVersion), Device = Number(row.DeviceVersion) })),
    ];

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (shown != Comparison.State)
        {
            shown = Comparison.State;
            open = Comparison.State == ObjectListState.Differs;
        }
    }

    private static string Number(byte value) => value.ToString(CultureInfo.InvariantCulture);

    private void Toggle() => open = !open;

    private DifferenceRow Row(TextDefinition group, ushort classId, string obis, string? firmware, string? device, object? arguments = null) =>
        new(Localizer.Text(group, arguments), ClassText(classId), obis, firmware, device);

    private string ClassText(ushort classId) => Names.ClassName(classId) is { } name
        ? $"{classId.ToString(CultureInfo.InvariantCulture)} {Localizer.Text(name)}"
        : Localizer.Text(CosemUiTexts.UnknownClass, new { ClassId = classId });

    private sealed record DifferenceRow(string Group, string ClassText, string Obis, string? FirmwareVersion, string? DeviceVersion);
}
