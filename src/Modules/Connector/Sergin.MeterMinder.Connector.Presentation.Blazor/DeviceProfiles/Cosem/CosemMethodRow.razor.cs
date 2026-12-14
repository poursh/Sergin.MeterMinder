using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>A method row: the method (index and Blue Book name), what it does, and its Run command. Run always asks first, in the editor under the row.</summary>
public sealed partial class CosemMethodRow
{
    private IReadOnlyList<CosemRowCommand> commands = [];
    private CosemRowCommand? open;

    [Parameter]
    [EditorRequired]
#pragma warning disable CA1720 // the COSEM object, named as the components' contract names it
    public CosemObjectDefinition Object { get; set; } = default!;
#pragma warning restore CA1720

    [Parameter]
    [EditorRequired]
    public CosemMethodDefinition Method { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemCatalog Catalog { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemRights Rights { get; set; } = default!;

    [Parameter]
    public string? SendingKey { get; set; }

    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public EventCallback<CosemRowSend> OnSend { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private string? HelpText => CosemUiTexts.MethodHelp(Object.ClassId, Method.Index) is { } help ? Localizer.Text(help) : null;

    protected override void OnParametersSet()
    {
        commands = CosemRowCommands.ForMethod(Object, Method, Catalog, Rights);

        if (open is { } editing && !commands.Any(command => command.Key == editing.Key))
        {
            open = null;
        }
    }

    private async Task ClickAsync(CosemRowCommand command)
    {
        if (!CosemRowEditor.Needed(command))
        {
            await OnSend.InvokeAsync(new CosemRowSend(command, Object, null, null));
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
}
