using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// Hosts <see cref="CosemFreeFormForm"/> in a dialog. Send closes the dialog and returns the <see cref="CosemSend"/> the
/// form built as the result's data; Cancel returns none. The page sends it.
/// </summary>
public sealed partial class CosemFreeFormDialog
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private void Done(CosemSend send) => MudDialog.Close(DialogResult.Ok(send));

    private void Cancel() => MudDialog.Cancel();
}
