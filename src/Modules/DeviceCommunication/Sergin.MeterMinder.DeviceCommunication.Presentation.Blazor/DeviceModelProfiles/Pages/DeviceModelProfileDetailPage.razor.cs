using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Pages;

/// <summary>
/// The detail and edit routes of a device model profile. A model profile is shown and edited in the Connection panel on its
/// model's page, so both routes send the browser to <c>/dm/manufacturers/{manufacturer}/models/{model}</c> (replacing the history
/// entry). The generated list still links its rows to the detail route, and the view guard needs a routable component for the
/// edit route the configuration declares; this page serves both. While Device Communication's copy of DeviceManagement's names has no row
/// for the model, its manufacturer is unknown: the browser goes to the list with <see cref="UnknownModelFlag"/>, which the list
/// answers with <see cref="DeviceModelProfileUiTexts.ModelUnknown"/> (a snackbar would not survive the redirect). A profile that
/// is not live, or that the reader cannot see, shows the usual problem and does not redirect.
/// </summary>
public sealed partial class DeviceModelProfileDetailPage
{
    /// <summary>The list's query flag that asks it to say the model's manufacturer is not known yet.</summary>
    internal const string UnknownModelFlag = "model-unknown";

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
        ErrorOr<DeviceModelProfileQueryResponse> result =
            await Dispatcher.SendAsync(new GetDeviceModelProfileByIdQueryCommand(new DeviceModelProfileId(Id)));

        if (result.IsError)
        {
            problem = ErrorPresenter.Present(result.FirstError);

            return;
        }

        problem = null;
        DeviceModelProfileQueryResponse profile = result.Value;

        Navigation.NavigateTo(
            profile.ManufacturerId is { } manufacturer
                ? $"/dm/manufacturers/{manufacturer}/models/{profile.DeviceModelId}"
                : $"/dc/device-model-profiles?{UnknownModelFlag}=true",
            replace: true);
    }
}
