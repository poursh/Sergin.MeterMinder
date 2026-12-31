using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Pages;

/// <summary>
/// The detail and edit routes of a device profile. A profile is shown and edited in the Connection panel on its device's page, so
/// both routes send the browser to <c>/dm/devices/{id}</c> (replacing the history entry, so Back does not return here). The
/// generated list still links its rows to the detail route, and the view guard needs a routable component for the edit route the
/// configuration declares; this page serves both. A profile that is not live, or that the reader cannot see, shows the usual
/// problem and does not redirect.
/// </summary>
public sealed partial class DeviceProfileDetailPage
{
    private SerginProblem? problem;

    [Parameter]
    public Guid Id { get; set; }

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    protected override async Task OnParametersSetAsync()
    {
        ErrorOr<DeviceProfileQueryResponse> result =
            await Dispatcher.SendAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(Id)));

        if (result.IsError)
        {
            problem = ErrorPresenter.Present(result.FirstError);

            return;
        }

        problem = null;
        Navigation.NavigateTo($"/dm/devices/{result.Value.DeviceId}", replace: true);
    }
}
