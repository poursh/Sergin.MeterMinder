using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// An attribute row: the attribute (index, Blue Book name, data type, static or dynamic), its latest value with when it was
/// read ("Not read" without one; "View" for a large value) and its commands. A command that needs a value or a confirmation opens <see cref="CosemRowEditor"/> under the row; any other sends at once.
/// </summary>
public sealed partial class CosemAttributeRow
{
    private IReadOnlyList<CosemRowCommand> commands = [];
    private CosemValueView? view;
    private CosemRowCommand? open;

    [Parameter]
    [EditorRequired]
    public CosemObjectDefinition CosemObject { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemAttributeDefinition Attribute { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemCatalog Catalog { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemRights Rights { get; set; } = default!;

    /// <summary>The latest successful Get of this attribute; null when it has none.</summary>
    [Parameter]
    public CosemAttributeValue? Value { get; set; }

    /// <summary>The latest scaler and unit of the object (attribute 3); a register's value shows scaled with it.</summary>
    [Parameter]
    public CosemAttributeValue? ScalerUnit { get; set; }

    /// <summary>For a profile's buffer: what its rows hold, once the meter was asked; cells it left out are filled in with it.</summary>
    [Parameter]
    public CosemProfileLayout? ProfileLayout { get; set; }

    /// <summary>False when the meter's association lists this attribute without read access: no Get is offered.</summary>
    [Parameter]
    public bool MeterAllowsRead { get; set; } = true;

    /// <summary>False when the meter's list names the attribute's selectors without by-entry: "Last rows" is not offered.</summary>
    [Parameter]
    public bool MeterReadsByEntry { get; set; } = true;

    [Parameter]
    public string? SendingKey { get; set; }

    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Parameter]
    public Func<CosemRowSend, Task<bool>> OnSend { get; set; } = _ => Task.FromResult(false);

    [Parameter]
    public EventCallback<CosemValueView> OnView { get; set; }

    /// <summary>The device's own name, typed to confirm a strong command.</summary>
    [Parameter]
    public string? DeviceName { get; set; }

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    // An attribute of a class the page does not know has no Blue Book name or type: its index and "unknown type" instead.
    private string NameText => Attribute.Name.Length > 0
        ? Attribute.Name
        : Localizer.Text(CosemUiTexts.UnnamedAttribute, new { Attribute.Index });

    private string DataTypeText => Attribute.DataType.Length > 0 ? Attribute.DataType : Localizer.Text(CosemUiTexts.UnknownType);

    // A register's value (class 3, attribute 2) shows with its scaler and unit once the scaler has been read.
    private string? Scaled => Value is { } read && ScalerUnit is { } scalerUnit && CosemObject.ClassId == 3 && Attribute.Index == 2
        ? CosemValueFormatter.Scaled(read.ResultXml, scalerUnit.ResultXml, Localizer)
        : null;

    private string? ReadText
    {
        get
        {
            if (Value is not { } latest)
            {
                return null;
            }

            string text = Localizer.Text(CosemUiTexts.ReadAt, new
            {
                Time = Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(latest.CompletedAtUtc, DateTimeKind.Utc)), TimeZone),
            });

            return Scaled is null ? text : text + " · " + Localizer.Text(CosemUiTexts.RawValue, new { Value = view?.Text });
        }
    }

    protected override void OnParametersSet()
    {
        commands = CosemRowCommands.ForAttribute(CosemObject, Attribute, Catalog, Rights, MeterAllowsRead, MeterReadsByEntry);
        CosemShape? shape = Attribute.Shape ?? Names.ShapeOf(CosemObject.ClassId, CosemObject.Obis, Attribute.Index);
        view = Value is { } latest ? CosemValueFormatter.Format(CosemObject.ClassId, Attribute.Index, latest.ResultXml, Localizer, shape, Names, ProfileLayout) : null;

        // The editor closes when its command is no longer offered (the object changed).
        if (open is { } editing && !commands.Any(command => command.Key == editing.Key))
        {
            open = null;
        }
    }

    private async Task ClickAsync(CosemRowCommand command)
    {
        // The sending button stays enabled to show its spinner: pressing it again sends nothing.
        if (command.Key == SendingKey)
        {
            return;
        }

        if (!CosemRowEditor.Needed(command))
        {
            await OnSend(new CosemRowSend(command, CosemObject, null, null));
            return;
        }

        open = open?.Key == command.Key ? null : command;
    }

    private async Task SendAsync(CosemRowSend send)
    {
        // The editor keeps what was typed until the send is accepted: a refused send leaves it open.
        if (await OnSend(send))
        {
            open = null;
        }
    }

    private void Close() => open = null;

    private async Task ViewAsync()
    {
        if (view is not null)
        {
            await OnView.InvokeAsync(view);
        }
    }
}
