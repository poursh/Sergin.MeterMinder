using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Add;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.ChangeVersion;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists.Components;

/// <summary>
/// The dialog of the firmware object list page that adds an object, or (given <see cref="Existing"/>) changes its version. Save
/// sends <see cref="AddFirmwareObjectCommand"/> or <see cref="ChangeFirmwareObjectVersionCommand"/> at the version the page read:
/// a validation refusal shows under its field and keeps the dialog open; so does any other refusal, a stale one after reading the
/// list's version again, with what was typed kept. Sent, the dialog closes and the page reads the list again. An empty number is
/// refused here, under its field, as <c>'{label}' must not be empty.</c>, and nothing is sent: the command takes plain numbers,
/// so "not typed" has no value in it.
/// </summary>
public sealed partial class FirmwareObjectDialog
{
    private IReadOnlyList<Error> errors = [];
    private bool busy;
    private bool changed;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>DeviceManagement's id of the firmware version, which is the list's id.</summary>
    [Parameter]
    [EditorRequired]
    public Guid FirmwareVersionId { get; set; }

    /// <summary>The object whose version is changed; null to add an object.</summary>
    [Parameter]
    public CosemObjectRow? Existing { get; set; }

    /// <summary>The version the page read the list at.</summary>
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

    /// <summary>The class id as typed.</summary>
    internal int? ClassId { get; set; }

    /// <summary>The OBIS code as typed.</summary>
    internal string? Obis { get; set; }

    /// <summary>The object's version as typed.</summary>
    internal int? ObjectVersion { get; set; }

    // The version the next save is sent at: the one the page read, replaced after a stale answer.
    internal RowVersion HeldVersion { get; private set; } = default!;

    protected override void OnInitialized()
    {
        HeldVersion = Version;

        if (Existing is { } row)
        {
            ClassId = row.ClassId;
            Obis = row.Obis;
            ObjectVersion = row.Version;
        }
    }

    private string? ErrorOf(string property) =>
        errors.FirstOrDefault(error => error.Type == ErrorType.Validation && error.Code == property) is { Description: { Length: > 0 } text }
            ? text
            : null;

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
            errors = EmptyFieldErrors();

            if (errors.Count == 0)
            {
                errors = await SendAsync();
            }

            if (errors.Count > 0)
            {
                if (errors.Any(VersionErrors.IsStale))
                {
                    await RefreshVersionAsync();
                }

                ErrorPresenter.Notify([.. errors.Where(error => error.Type != ErrorType.Validation)]);
                return;
            }

            Snackbar.Add(Localizer.Text(Existing is null ? FirmwareObjectListUiTexts.ObjectAdded : FirmwareObjectListUiTexts.VersionChanged), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    // A number left empty is the dialog's to refuse; the rest is the command's. Nothing is sent while a number is empty, so the command's other field errors appear on the next Save.
    private List<Error> EmptyFieldErrors()
    {
        List<Error> empty = [];

        if (ClassId is null)
        {
            empty.Add(NotEmpty(nameof(AddFirmwareObjectCommand.ClassId), FirmwareObjectListTexts.ClassId.Label));
        }

        if (ObjectVersion is null)
        {
            empty.Add(NotEmpty(nameof(AddFirmwareObjectCommand.Version), FirmwareObjectListTexts.Version.Label));
        }

        return empty;
    }

    private Error NotEmpty(string property, TextDefinition label) =>
        Error.Validation(property, Localizer.Text(CommonValidationTexts.NotEmptyValidator, new { PropertyName = Localizer.Text(label) }));

    private async Task<IReadOnlyList<Error>> SendAsync()
    {
        var list = new FirmwareVersionReference(FirmwareVersionId);
        int classId = ClassId!.Value;
        string obis = Obis ?? string.Empty;
        int version = ObjectVersion!.Value;

        if (Existing is null)
        {
            ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> added =
                await Dispatcher.SendVersionedAsync(new AddFirmwareObjectCommand(list, classId, obis, version), HeldVersion);

            return added.IsError ? added.Errors : [];
        }

        ErrorOr<Versioned<ChangeFirmwareObjectVersionCommandResponse>> changedVersion =
            await Dispatcher.SendVersionedAsync(new ChangeFirmwareObjectVersionCommand(list, classId, obis, version), HeldVersion);

        return changedVersion.IsError ? changedVersion.Errors : [];
    }

    // A stale answer means the list moved on: read its version again, keep what was typed and say so, so the next save is sent
    // at the current version instead of failing the same way.
    private async Task RefreshVersionAsync()
    {
        ErrorOr<Versioned<FirmwareObjectListResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(new FirmwareVersionReference(FirmwareVersionId)));

        if (!current.IsError)
        {
            HeldVersion = current.Value.Version;
            changed = true;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
