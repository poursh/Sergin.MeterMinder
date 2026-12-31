using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Runtime;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The Edit connection dialog of the Connection panel: the device's logical name, its system title (not asked where the
/// standard derives it from the name or signs in without one: the stored title is then kept) and its connection profile, with "Inherit from model" for none of its own. Save sends
/// <see cref="UpdateDeviceProfileCommand"/> at the version the panel read: a validation refusal shows under its field and
/// keeps the dialog open; so does any other refusal, a stale one after reading the version again, with what was typed kept;
/// sent, the dialog closes and the panel reads the profile again.
/// </summary>
public sealed partial class EditDeviceConnectionDialog
{
    private const int MaxOptions = 200;

    private static readonly string[] FieldCodes =
    [
        nameof(UpdateDeviceProfileCommand.LogicalDeviceName),
        nameof(UpdateDeviceProfileCommand.SystemTitleHex),
        nameof(UpdateDeviceProfileCommand.ConnectionProfileId),
    ];

    private string? name;
    private string? systemTitle;
    private Guid? connectionProfile;
    private IReadOnlyList<PickerOption> options = [];
    private IReadOnlyList<Error> errors = [];
    private bool busy;
    private bool changed;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The profile as the panel read it: the values the fields start with.</summary>
    [Parameter]
    [EditorRequired]
    public DeviceProfileQueryResponse Record { get; set; } = default!;

    /// <summary>The version the panel read the profile at.</summary>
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

    [Inject]
    private DeviceStandardRegistry Standards { get; set; } = default!;

    [Inject]
    private TextCatalog Texts { get; set; } = default!;

    // The version the next save is sent at: the one the panel read, replaced after a stale answer.
    internal RowVersion HeldVersion { get; private set; } = default!;

    private IDeviceStandard Standard => Standards.Get(Record.Standard);

    private bool AsksSystemTitle => !Standard.DerivesSystemTitle && Standard.SignIn == DeviceSignIn.Keys;

    private string? NameHint => Texts.LogicalNameHintOf(Standard) is { } hint ? Localizer.Text(hint) : null;

    protected override async Task OnInitializedAsync()
    {
        HeldVersion = Version;
        name = Record.LogicalDeviceName;
        systemTitle = Record.SystemTitleHex;
        connectionProfile = Record.ConnectionProfileId;

        ErrorOr<ListQueryResponse<GetConnectionProfileListItem>> loaded = await Dispatcher.SendAsync(
            new GetConnectionProfileListQueryCommand(Paggination.Create(MaxOptions, 1)));

        if (loaded.IsError)
        {
            ErrorPresenter.Notify(loaded.FirstError);
        }
        else
        {
            options = [.. loaded.Value.Data.Select(item => new PickerOption(item.Id, item.Name))];
        }
    }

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
            ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new UpdateDeviceProfileCommand(
                    new DeviceProfileId(Record.Id),
                    string.IsNullOrWhiteSpace(name) ? null : new LogicalDeviceName(name.Trim()),
                    AsksSystemTitle ? systemTitle : null,
                    connectionProfile is { } id ? new ConnectionProfileId(id) : null),
                HeldVersion);

            if (result.IsError)
            {
                errors = result.Errors;

                if (result.Errors.Any(VersionErrors.IsStale))
                {
                    await RefreshVersionAsync();
                }

                ConnectionErrors.NotifySave(ErrorPresenter, Snackbar, Localizer, result.Errors, FieldCodes);
                return;
            }

            Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.ConnectionSaved), Severity.Success);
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
        ErrorOr<Versioned<DeviceProfileQueryResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(Record.Id)));

        if (!current.IsError)
        {
            HeldVersion = current.Value.Version;
            changed = true;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
