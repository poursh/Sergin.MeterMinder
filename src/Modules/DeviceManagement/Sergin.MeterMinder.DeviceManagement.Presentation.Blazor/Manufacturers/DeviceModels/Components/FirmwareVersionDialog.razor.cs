using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Update;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Manufacturers.DeviceModels.Components;

/// <summary>
/// The dialog of the Firmware versions panel that adds a firmware version or, given a <see cref="Record"/>, edits one. Save
/// sends the typed command at the manufacturer's version the panel read: a validation refusal shows under its field and
/// keeps the dialog open; so does any other refusal, a stale one after reading the manufacturer's version again, with what
/// was typed kept; sent, the dialog closes and the panel reads its rows again.
/// </summary>
public sealed partial class FirmwareVersionDialog
{
    private string? version;
    private DateTime? releaseDate;
    private string? note;
    private IReadOnlyList<Error> errors = [];
    private bool busy;
    private bool changed;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public ManufacturerId ManufacturerId { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public DeviceModelInternalId DeviceModelId { get; set; } = default!;

    /// <summary>The row to edit; null adds a new version.</summary>
    [Parameter]
    public FirmwareVersionListItem? Record { get; set; }

    /// <summary>The version the panel read the manufacturer at.</summary>
    [Parameter]
    [EditorRequired]
    public RowVersion ManufacturerVersion { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    // The version the next save is sent at: the one the panel read, replaced after a stale answer.
    internal RowVersion HeldVersion { get; private set; } = default!;

    protected override void OnInitialized()
    {
        HeldVersion = ManufacturerVersion;
        version = Record?.Version;
        releaseDate = Record?.ReleaseDate?.ToDateTime(TimeOnly.MinValue);
        note = Record?.Note;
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
            FirmwareVersionText text = new(version ?? string.Empty);
            DateOnly? date = releaseDate is { } picked ? DateOnly.FromDateTime(picked) : null;
            FirmwareVersionNote? noteText = string.IsNullOrWhiteSpace(note) ? null : new FirmwareVersionNote(note);

            IReadOnlyList<Error> failure = Record is null
                ? await AddAsync(text, date, noteText)
                : await UpdateAsync(Record.Id, text, date, noteText);

            if (failure.Count > 0)
            {
                errors = failure;

                if (failure.Any(VersionErrors.IsStale))
                {
                    await RefreshVersionAsync();
                }

                ErrorPresenter.Notify([.. failure.Where(error => error.Type != ErrorType.Validation)]);
                return;
            }

            Snackbar.Add(Localizer.Text(Record is null ? FirmwareVersionUiTexts.Added : FirmwareVersionUiTexts.Saved), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    private async Task<IReadOnlyList<Error>> AddAsync(FirmwareVersionText text, DateOnly? date, FirmwareVersionNote? noteText)
    {
        ErrorOr<Versioned<AddFirmwareVersionCommandResponse>> added = await Dispatcher.SendVersionedAsync(
            new AddFirmwareVersionCommand(ManufacturerId, DeviceModelId, text, date, noteText), HeldVersion);

        return added.IsError ? added.Errors : [];
    }

    private async Task<IReadOnlyList<Error>> UpdateAsync(Guid id, FirmwareVersionText text, DateOnly? date, FirmwareVersionNote? noteText)
    {
        ErrorOr<Versioned<UpdateFirmwareVersionCommandResponse>> updated = await Dispatcher.SendVersionedAsync(
            new UpdateFirmwareVersionCommand(ManufacturerId, DeviceModelId, new FirmwareVersionId(id), text, date, noteText), HeldVersion);

        return updated.IsError ? updated.Errors : [];
    }

    // A stale answer means the manufacturer moved on: read its version again, keep what was typed and say so, so the next save
    // is sent at the current version instead of failing the same way.
    private async Task RefreshVersionAsync()
    {
        ErrorOr<Versioned<ManufacturerQueryResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetManufacturerByIdQueryCommand(ManufacturerId));

        if (!current.IsError)
        {
            HeldVersion = current.Value.Version;
            changed = true;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
