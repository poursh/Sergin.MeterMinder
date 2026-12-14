using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// An attribute row: the attribute (index, Blue Book name, data type, static or dynamic), its latest value with when it was
/// read ("Not read" without one; "View" for a large value; a buffer says its rows come with the date and entry reads) and its
/// commands. A command that needs a value or a confirmation opens <see cref="CosemRowEditor"/> under the row; any other sends at once.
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

    [Parameter]
    public string? SendingKey { get; set; }

    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Parameter]
    public EventCallback<CosemRowSend> OnSend { get; set; }

    [Parameter]
    public EventCallback<CosemValueView> OnView { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    private string? ReadText => Value is { } latest
        ? Localizer.Text(CosemUiTexts.ReadAt, new
        {
            Time = Formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(latest.CompletedAtUtc, DateTimeKind.Utc)), TimeZone),
        })
        : null;

    protected override void OnParametersSet()
    {
        commands = CosemRowCommands.ForAttribute(CosemObject, Attribute, Catalog, Rights);
        view = Value is { } latest ? CosemValueFormatter.Format(CosemObject.ClassId, Attribute.Index, latest.ResultXml, Localizer) : null;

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
            await OnSend.InvokeAsync(new CosemRowSend(command, CosemObject, null, null));
            return;
        }

        open = open?.Key == command.Key ? null : command;
    }

    private async Task SendAsync(CosemRowSend send)
    {
        open = null;
        await OnSend.InvokeAsync(send);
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
