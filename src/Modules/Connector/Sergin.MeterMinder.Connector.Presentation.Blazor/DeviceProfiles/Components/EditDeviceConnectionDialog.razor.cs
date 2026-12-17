using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Runtime;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The Edit connection dialog of the Connection panel: the device's logical name, its system title (not asked where the
/// standard derives it from the name) and its connection profile, with "Inherit from model" for none of its own. Save sends
/// <see cref="UpdateDeviceProfileCommand"/> at the version the panel read: a validation refusal shows under its field and
/// keeps the dialog open; a stale one is reported and closes it, so the panel reads the profile again.
/// </summary>
public sealed partial class EditDeviceConnectionDialog
{
    private const int MaxOptions = 200;

    private string? name;
    private string? systemTitle;
    private Guid? connectionProfile;
    private IReadOnlyList<PickerOption> options = [];
    private IReadOnlyList<Error> errors = [];
    private bool busy;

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

    protected override async Task OnInitializedAsync()
    {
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
                    Record.Standard == DeviceStandardCode.Fid2 ? null : systemTitle,
                    connectionProfile is { } id ? new ConnectionProfileId(id) : null),
                Version);

            if (result.IsError)
            {
                errors = result.Errors;
                ConnectionErrors.Notify(
                    ErrorPresenter,
                    Snackbar,
                    Localizer,
                    [.. result.Errors.Where(error => error.Type != ErrorType.Validation || error.Code == DeviceProfileErrorCodes.NotPermittedOnScope)]);

                if (result.Errors.Any(VersionErrors.IsStale))
                {
                    MudDialog.Close(DialogResult.Ok(false));
                }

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

    private void Cancel() => MudDialog.Cancel();
}
