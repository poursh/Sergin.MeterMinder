using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.OpenMissing;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.SetKeys;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.MeterProfiles.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.MeterProfiles;

/// <summary>
/// The meter profiles' generated views. A profile is opened by its device, never created by hand, so the create route is
/// the Open missing profiles page (a hand-written page sending <see cref="OpenMissingMeterProfilesCommand"/>, the root's
/// one creation command). The keys show as Set or Not set; Set keys is hidden from the generated actions and sent by the
/// detail's keys section, whose dialog draws the three write-only fields.
/// </summary>
internal sealed class MeterProfileViewConfiguration : IAggregateViewConfiguration<MeterProfile>
{
    public void Configure(AggregateViewBuilder<MeterProfile> view)
    {
        view.Title(MeterProfileUiTexts.Title)
            .Routes(
                "/cn/meter-profiles",
                id => $"/cn/meter-profiles/{id}",
                "/cn/meter-profiles/open-missing",
                id => $"/cn/meter-profiles/{id}/edit");

        view.Command<OpenMissingMeterProfilesCommand>().Label(MeterProfileUiTexts.OpenMissing).Icon(MudBlazor.Icons.Material.Filled.PlaylistAdd);
        view.Command<SetMeterKeysCommand>().Hidden();

        view.Detail<MeterProfileQueryResponse>(detail =>
        {
            detail.Title(x => x.LogicalDeviceName);
            detail.Field(x => x.DeviceId).Shown().Link(profile => $"/dm/devices/{profile.DeviceId}");
            detail.Field(x => x.ConnectionSettingsName).Link(profile => $"/cn/connection-settings/{profile.ConnectionSettingsId}");
            detail.Field(x => x.Status).Component<MeterProfileStatusValue>();
            detail.Field(x => x.EncryptionKeySet).BoolTexts(MeterProfileUiTexts.KeySet, MeterProfileUiTexts.KeyNotSet);
            detail.Field(x => x.AuthenticationKeySet).BoolTexts(MeterProfileUiTexts.KeySet, MeterProfileUiTexts.KeyNotSet);
            detail.Field(x => x.MasterKeySet).BoolTexts(MeterProfileUiTexts.KeySet, MeterProfileUiTexts.KeyNotSet);
        });
        view.List<GetMeterProfileListItem>(list =>
        {
            list.Title(x => x.LogicalDeviceName).SearchPlaceholder(MeterProfileUiTexts.SearchPlaceholder);
            list.Field(x => x.Status).Component<MeterProfileStatusValue>();
            list.Field(x => x.EncryptionKeySet).BoolTexts(MeterProfileUiTexts.KeySet, MeterProfileUiTexts.KeyNotSet);
            list.Field(x => x.AuthenticationKeySet).BoolTexts(MeterProfileUiTexts.KeySet, MeterProfileUiTexts.KeyNotSet);
            list.Field(x => x.MasterKeySet).BoolTexts(MeterProfileUiTexts.KeySet, MeterProfileUiTexts.KeyNotSet);
        });
        view.Form<UpdateMeterProfileCommand>(form => form.Title(MeterProfileUiTexts.EditTitle));

        view.Slot<MeterProfileKeysSlot>(SerginViewSlot.DetailEntities);
    }
}
