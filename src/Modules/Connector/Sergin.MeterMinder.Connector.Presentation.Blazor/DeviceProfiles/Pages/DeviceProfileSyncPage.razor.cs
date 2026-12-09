using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.SharedKernel.Presentation.Blazor.Actions;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Pages;

/// <summary>
/// Sync from Device Management (rung 3, a hand-written page): what it does, and the button that sends
/// <see cref="SyncFromDeviceManagementCommand"/>. Sent, it reports what it copied and opened and goes back to the list;
/// refused (no settings to open on, or no right to read the devices), it shows why and stays.
/// </summary>
public sealed partial class DeviceProfileSyncPage
{
    private const string ListRoute = "/cn/device-profiles";

    private bool running;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    private static IReadOnlyList<SerginBreadcrumb> Trail { get; } =
        [SerginBreadcrumb.Of(ConnectorNavigation.DeviceProfiles), new(DeviceProfileUiTexts.Sync)];

    private IReadOnlyList<SerginPageAction> Actions =>
    [
        new(
            DeviceProfileUiTexts.Sync,
            Icons.Material.Filled.Sync,
            SerginActionKind.Primary,
            OnClick: EventCallback.Factory.Create(this, RunAsync),
            Permission: DeviceProfilePermissions.Update,
            AnyScope: true,
            Disabled: running),
        new(CommonTexts.Cancel, null, SerginActionKind.Secondary, Href: ListRoute),
    ];

    // Internal, not private: a test may drive the button as a click does.
    internal async Task RunAsync()
    {
        running = true;
        ErrorOr<SyncFromDeviceManagementCommandResponse> result;

        try
        {
            result = await Dispatcher.SendAsync(new SyncFromDeviceManagementCommand());
        }
        finally
        {
            running = false;
        }

        if (result.IsError)
        {
            ErrorPresenter.Notify(result.Errors);
            return;
        }

        Snackbar.Add(Localizer.Text(
                DeviceProfileUiTexts.SyncDone,
                new { Devices = result.Value.DevicesCopied, Models = result.Value.ModelsCopied, Opened = result.Value.ProfilesOpened, ModelsOpened = result.Value.ModelProfilesOpened }), Severity.Success);
        Navigation.NavigateTo(ListRoute);
    }
}
