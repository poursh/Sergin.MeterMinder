using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.OpenMissing;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.SetKeys;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles;

/// <summary>
/// The device profiles' generated views. A profile is opened by its device, never created by hand, so the create route is
/// the Open missing profiles page (a hand-written page sending <see cref="OpenMissingDeviceProfilesCommand"/>, the root's
/// one creation command). The keys show as Set or Not set; Set keys is hidden from the generated actions and sent by the
/// detail's keys section, whose dialog draws the three write-only fields.
/// </summary>
internal sealed class DeviceProfileViewConfiguration : IAggregateViewConfiguration<DeviceProfile>
{
    public void Configure(AggregateViewBuilder<DeviceProfile> view)
    {
        view.Title(DeviceProfileUiTexts.Title)
            .Routes(
                "/cn/device-profiles",
                id => $"/cn/device-profiles/{id}",
                "/cn/device-profiles/open-missing",
                id => $"/cn/device-profiles/{id}/edit");

        view.Command<OpenMissingDeviceProfilesCommand>().Label(DeviceProfileUiTexts.OpenMissing).Icon(MudBlazor.Icons.Material.Filled.PlaylistAdd);
        view.Command<SetDeviceKeysCommand>().Hidden();

        view.Detail<DeviceProfileQueryResponse>(detail =>
        {
            detail.Title(x => x.LogicalDeviceName);
            detail.Field(x => x.DeviceId).Shown().Link(profile => $"/dm/devices/{profile.DeviceId}");
            detail.Field(x => x.ConnectionProfileName).Link(profile => $"/cn/connection-profiles/{profile.ConnectionProfileId}");
            detail.Field(x => x.Status).Component<DeviceProfileStatusValue>();
            detail.Field(x => x.EncryptionKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            detail.Field(x => x.AuthenticationKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            detail.Field(x => x.MasterKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
        });
        view.List<GetDeviceProfileListItem>(list =>
        {
            list.Title(x => x.LogicalDeviceName).SearchPlaceholder(DeviceProfileUiTexts.SearchPlaceholder);
            list.Field(x => x.Status).Component<DeviceProfileStatusValue>();
            list.Field(x => x.EncryptionKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            list.Field(x => x.AuthenticationKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
            list.Field(x => x.MasterKeySet).BoolTexts(DeviceProfileUiTexts.KeySet, DeviceProfileUiTexts.KeyNotSet);
        });
        view.Form<UpdateDeviceProfileCommand>(form => form.Title(DeviceProfileUiTexts.EditTitle));

        view.Slot<DeviceProfileKeysSlot>(SerginViewSlot.DetailEntities);
    }
}
