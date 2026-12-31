using MediatR;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The Set password dialog of both Connection panels: a device's own password, or its model's default. The field starts empty
/// and never shows the stored one. Save sends at the version the panel read: a validation refusal shows under the field and
/// keeps the dialog open with what was typed; so does any other refusal, a stale one after reading the version again; sent,
/// the dialog closes and the panel reads its profile again. It cannot be dismissed while it sends.
/// </summary>
public sealed partial class SetPasswordDialog
{
    private static readonly string[] FieldCodes = [nameof(SetDevicePasswordCommand.Password)];

    private bool busy;
    private bool changed;
    private IReadOnlyList<Error> errors = [];

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The device profile, or the model profile when <see cref="ForModel"/>.</summary>
    [Parameter]
    public Guid Id { get; set; }

    /// <summary>Whether the password is a model's default.</summary>
    [Parameter]
    public bool ForModel { get; set; }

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

    /// <summary>The password as typed.</summary>
    internal string? Password { get; set; }

    // The version the next save is sent at: the one the panel held, replaced after a stale answer.
    internal RowVersion HeldVersion { get; private set; } = default!;

    private string? PasswordError =>
        errors.FirstOrDefault(error => error.Type == ErrorType.Validation && FieldCodes.Contains(error.Code)) is { Description: { Length: > 0 } text }
            ? text
            : null;

    protected override void OnInitialized() => HeldVersion = Version;

    // Internal, not private: a test may drive Save as the button does.
    internal async Task SaveAsync()
    {
        if (busy)
        {
            return;
        }

        busy = true;

        try
        {
            await MudDialog.HoldOpenAsync();

            string password = Password ?? string.Empty;
            errors = ForModel
                ? await SendAsync(new SetDefaultPasswordCommand(new DeviceModelProfileId(Id), password))
                : await SendAsync(new SetDevicePasswordCommand(new DeviceProfileId(Id), password));

            if (errors.Count > 0)
            {
                if (errors.Any(VersionErrors.IsStale))
                {
                    await RefreshVersionAsync();
                }

                ConnectionErrors.NotifySave(ErrorPresenter, Snackbar, Localizer, errors, FieldCodes);
                await MudDialog.LetCloseAsync();
                return;
            }

            Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.PasswordSaved), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    private async Task<IReadOnlyList<Error>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> command)
    {
        ErrorOr<Versioned<TResponse>> result = await Dispatcher.SendVersionedAsync(command, HeldVersion);

        return result.IsError ? result.Errors : [];
    }

    // A stale answer means the record moved on: read its version again, keep what was typed and say so, so the next save is
    // sent at the current version instead of failing the same way.
    private async Task RefreshVersionAsync()
    {
        RowVersion? current = ForModel
            ? await VersionOfAsync(new GetDeviceModelProfileByIdQueryCommand(new DeviceModelProfileId(Id)))
            : await VersionOfAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(Id)));

        if (current is not null)
        {
            HeldVersion = current;
            changed = true;
        }
    }

    private async Task<RowVersion?> VersionOfAsync<TResponse>(IRequest<ErrorOr<TResponse>> query)
    {
        ErrorOr<Versioned<TResponse>> read = await Dispatcher.SendVersionedAsync(query);

        return read.IsError ? null : read.Value.Version;
    }

    private void Cancel() => MudDialog.Cancel();
}
