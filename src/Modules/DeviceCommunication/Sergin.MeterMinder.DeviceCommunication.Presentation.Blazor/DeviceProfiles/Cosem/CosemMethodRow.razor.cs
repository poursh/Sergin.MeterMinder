using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>A method row: the method (index and Blue Book name), what it does, and its Run command. Run always asks first, in the editor under the row.</summary>
public sealed partial class CosemMethodRow
{
    private IReadOnlyList<CosemRowCommand> commands = [];
    private CosemRowCommand? open;

    [Parameter]
    [EditorRequired]
    public CosemObjectDefinition CosemObject { get; set; } = default!;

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
    public Func<CosemRowSend, Task<bool>> OnSend { get; set; } = _ => Task.FromResult(false);

    /// <summary>The device's own name, typed to confirm a strong command.</summary>
    [Parameter]
    public string? DeviceName { get; set; }

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private string? HelpText => Names.MethodHelp(CosemObject, Method) is { } help ? Localizer.Text(help) : null;

    protected override void OnParametersSet()
    {
        commands = CosemRowCommands.ForMethod(CosemObject, Method, Catalog, Rights);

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
}
