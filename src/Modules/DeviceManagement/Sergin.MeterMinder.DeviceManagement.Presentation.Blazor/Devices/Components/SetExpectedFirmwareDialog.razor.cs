using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// The dialog of the Firmware panel that sets the device's expected firmware: a choice among its model's live versions, newest
/// first, or none. Save sends <see cref="SetDeviceExpectedFirmwareCommand"/> at the version the panel read: a refusal shows in
/// the dialog and keeps it open; a stale one after reading the device's version again, with the choice kept; sent, the dialog
/// closes and the panel reads the device again.
/// </summary>
public sealed partial class SetExpectedFirmwareDialog
{
    // The "Not set" choice is Guid.Empty, not null: a select shows and picks a real value, where a null one shows nothing.
    private Guid selected;
    private IReadOnlyList<FirmwareVersionListItem> options = [];
    private string? errorText;
    private bool loaded;
    private bool busy;
    private bool changed;

    /// <summary>The value of the "Not set" choice: no firmware expected.</summary>
    internal static Guid NotSet => Guid.Empty;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The device as the panel read it: its model and the version it expects now.</summary>
    [Parameter]
    [EditorRequired]
    public DeviceQueryResponse Device { get; set; } = default!;

    /// <summary>The version the panel read the device at.</summary>
    [Parameter]
    [EditorRequired]
    public RowVersion DeviceVersion { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    // The version the next save is sent at: the one the panel read, replaced after a stale answer.
    internal RowVersion HeldVersion { get; private set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        HeldVersion = DeviceVersion;
        selected = Device.ExpectedFirmwareId ?? NotSet;

        ErrorOr<IReadOnlyList<FirmwareVersionListItem>> list = await Dispatcher.SendAsync(
            new GetFirmwareVersionListQueryCommand(new ManufacturerId(Device.ManufacturerId), new DeviceModelInternalId(Device.DeviceModelId)));

        if (list.IsError)
        {
            ErrorPresenter.Notify(list.FirstError);
        }
        else
        {
            options = list.Value;
            loaded = true;
        }
    }

    private string OptionText(FirmwareVersionListItem option) =>
        option.ReleaseDate is { } date
            ? Localizer.Text(
                DeviceUiTexts.FirmwareOption,
                new { option.Version, Date = Formatter.Date(new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), TimeZoneInfo.Utc) })
            : option.Version;

    // Internal, not private: a test may drive Save as the button does.
    internal async Task SaveAsync()
    {
        busy = true;
        errorText = null;

        try
        {
            ErrorOr<Versioned<SetDeviceExpectedFirmwareCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new SetDeviceExpectedFirmwareCommand(new DeviceIntenralId(Device.Id), selected != NotSet ? new FirmwareVersionId(selected) : null),
                HeldVersion);

            if (result.IsError)
            {
                errorText = result.Errors.Where(error => error.Type == ErrorType.Validation).Select(error => error.Description).FirstOrDefault();

                if (result.Errors.Any(VersionErrors.IsStale))
                {
                    await RefreshVersionAsync();
                }

                ErrorPresenter.Notify([.. result.Errors.Where(error => error.Type != ErrorType.Validation)]);
                return;
            }

            Snackbar.Add(Localizer.Text(DeviceUiTexts.ExpectedFirmwareSaved), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    // A stale answer means the device moved on: read its version again, keep the choice and say so, so the next save is sent at
    // the current version instead of failing the same way.
    private async Task RefreshVersionAsync()
    {
        ErrorOr<Versioned<DeviceQueryResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(Device.Id)));

        if (!current.IsError)
        {
            HeldVersion = current.Value.Version;
            changed = true;
        }
    }

    private void Cancel() => MudDialog.Cancel();
}
