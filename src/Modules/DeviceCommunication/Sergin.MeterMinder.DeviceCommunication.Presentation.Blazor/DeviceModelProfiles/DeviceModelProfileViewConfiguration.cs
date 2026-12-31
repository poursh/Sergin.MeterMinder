using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearFirmwareConnection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetFirmwareConnection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles;

/// <summary>
/// The device model profiles' generated views. A model profile is opened from DeviceManagement's models (by their events, or
/// by Sync from Device Management), never created by hand, and it has no creation command, so it declares no create route
/// (the view registry refuses one with nothing to send). The keys show as Set or Not set. A model profile is shown and edited
/// in the Connection panel on its model's page (<c>DeviceModelConnectionPanel</c>), so the detail and edit routes are redirects
/// (<c>DeviceModelProfileDetailPage</c>); Set default keys, Clear and their password counterparts are hidden from the
/// generated actions because the panel sends them.
/// </summary>
internal sealed class DeviceModelProfileViewConfiguration : IAggregateViewConfiguration<DeviceModelProfile>
{
    public void Configure(AggregateViewBuilder<DeviceModelProfile> view)
    {
        // The detail and edit routes stay declared: the list's rows link to the detail route, and the view guard demands a routable
        // component for every declared route (the edit route needs an update command, hence the Form below). Both routes are
        // served by the redirect page to the model's DeviceManagement page.
        view.Title(DeviceModelProfileUiTexts.Title)
            .Routes(
                "/dc/device-model-profiles",
                id => $"/dc/device-model-profiles/{id}",
                edit: id => $"/dc/device-model-profiles/{id}/edit");

        view.Command<SetDefaultKeysCommand>().Hidden();
        view.Command<ClearDefaultKeyCommand>().Hidden();
        view.Command<SetDefaultPasswordCommand>().Hidden();
        view.Command<ClearDefaultPasswordCommand>().Hidden();
        view.Command<SetFirmwareConnectionCommand>().Hidden();
        view.Command<ClearFirmwareConnectionCommand>().Hidden();

        view.Detail<DeviceModelProfileQueryResponse>(detail =>
        {
            detail.Title(x => x.ModelName);
            detail.Field(x => x.Standard).Component<DeviceStandardValue>();
            detail.Field(x => x.ConnectionProfileName).Link(profile => profile.ConnectionProfileId is { } id
                ? $"/dc/connection-profiles/{id}"
                : "/dc/connection-profiles");
            detail.Field(x => x.EncryptionKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            detail.Field(x => x.AuthenticationKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            detail.Field(x => x.MasterKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
        });
        view.List<GetDeviceModelProfileListItem>(list =>
        {
            list.Title(x => x.ModelName).SearchPlaceholder(DeviceModelProfileUiTexts.SearchPlaceholder);
            list.Field(x => x.Standard).Component<DeviceStandardValue>();
            list.Field(x => x.EncryptionKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            list.Field(x => x.AuthenticationKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            list.Field(x => x.MasterKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
        });
        view.Form<UpdateDeviceModelProfileCommand>(form => form.Title(DeviceModelProfileUiTexts.EditTitle));
    }
}
