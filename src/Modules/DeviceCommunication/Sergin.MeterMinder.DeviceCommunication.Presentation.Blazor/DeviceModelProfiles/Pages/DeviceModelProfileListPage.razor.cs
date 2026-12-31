using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Pages;

/// <summary>
/// The generated device model profile list. It says so when a model profile's page sent the reader here because the Connector
/// does not know the model's manufacturer yet (<see cref="DeviceModelProfileDetailPage"/>).
/// </summary>
public sealed partial class DeviceModelProfileListPage
{
    [SupplyParameterFromQuery(Name = DeviceModelProfileDetailPage.UnknownModelFlag)]
    public bool ModelUnknown { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;
}
