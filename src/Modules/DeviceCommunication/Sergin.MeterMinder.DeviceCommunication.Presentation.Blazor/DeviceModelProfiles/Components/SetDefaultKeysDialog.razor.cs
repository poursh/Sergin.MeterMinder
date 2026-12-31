using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;

/// <summary>
/// The Set default keys dialog, the device profile's <c>SetKeysDialog</c> for a model: three write-only fields that start
/// empty and never show a stored key; a field left blank keeps it. Save sends <see cref="SetDefaultKeysCommand"/> at the
/// version the detail view holds: a validation refusal shows under its field and keeps the dialog open with what was typed;
/// any other refusal (a stale version, no right) is reported and keeps it open, a stale one after reading the version again;
/// sent, the dialog closes and the view reads the profile again.
/// </summary>
public sealed partial class SetDefaultKeysDialog
{
    private string? encryption;
    private string? authentication;
    private string? master;
    private bool busy;
    private bool changed;
    private IReadOnlyList<Error> errors = [];

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter]
    public Guid Id { get; set; }

    [Parameter]
    [EditorRequired]
    public RowVersion Version { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    // The version the next save is sent at: the one the view held, replaced after a stale answer.
    internal RowVersion HeldVersion { get; private set; } = default!;

    protected override void OnInitialized() => HeldVersion = Version;

    private string? ErrorOf(string property) =>
        errors.FirstOrDefault(error => error.Type == ErrorType.Validation && error.Code == property) is { Description: { Length: > 0 } text }
            ? text
            : null;

    // Internal, not private: a test may drive Save as the button does.
    internal async Task SaveAsync()
    {
        busy = true;

        try
        {
            ErrorOr<Versioned<SetDefaultKeysCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new SetDefaultKeysCommand(new DeviceModelProfileId(Id), encryption, authentication, master), HeldVersion);

            if (result.IsError)
            {
                errors = result.Errors;

                if (result.Errors.Any(VersionErrors.IsStale))
                {
                    await RefreshVersionAsync();
                }

                ErrorPresenter.Notify([.. result.Errors.Where(error => error.Type != ErrorType.Validation)]);
                return;
            }

            Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.KeysSaved), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    // A stale answer means the record moved on: read its version again, keep what was typed and say so, so the next save is
    // sent at the current version instead of failing the same way.
    private async Task RefreshVersionAsync()
    {
        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(new DeviceModelProfileId(Id)));

        if (!current.IsError)
        {
            HeldVersion = current.Value.Version;
            changed = true;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
