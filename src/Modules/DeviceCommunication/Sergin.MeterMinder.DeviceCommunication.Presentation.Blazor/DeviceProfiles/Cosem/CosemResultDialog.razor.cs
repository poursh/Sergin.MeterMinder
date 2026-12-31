using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// One result in a dialog. A list of structures shows as a Table tab beside a Raw XML tab; any other value as its text
/// (with the XML under it). The dialog's title is the dialog service's; <see cref="Subtitle"/> is the line under it, both
/// built by the page from <see cref="CosemUiTexts"/>. There is no Copy button: the raw XML is selectable text.
/// </summary>
public sealed partial class CosemResultDialog
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The line under the title: what the result belongs to; empty for none.</summary>
    [Parameter]
    public string Subtitle { get; set; } = string.Empty;

    /// <summary>The value to show.</summary>
    [Parameter]
    [EditorRequired]
    public CosemValueView View { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private void Close() => MudDialog.Close();
}
