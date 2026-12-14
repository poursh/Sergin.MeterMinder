using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.SetKeys;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles;

/// <summary>
/// The device profiles' generated views. A profile is opened by its device, never created by hand, so there is no create
/// route: Sync from Device Management (<see cref="SyncFromDeviceManagementCommand"/>, a task over the collection) is the
/// list's header action, which starts a run in the current scope, with Schedule… and Schedules beside it. The detail shows the device standard and where the connection profile comes from (value texts);
/// the keys show in the detail's keys section as Own, From model or Not set, which sends Set keys (its dialog draws the three
/// write-only fields) and Clear, both hidden from the generated actions. The list shows what the device uses, as the detail
/// does: the effective connection profile and where it comes from, and each key as Own, From model or Not set. The three COSEM
/// request tasks are hidden from the generated actions: the COSEM commands page sends them.
/// </summary>
internal sealed class DeviceProfileViewConfiguration : IAggregateViewConfiguration<DeviceProfile>
{
    public void Configure(AggregateViewBuilder<DeviceProfile> view)
    {
        view.Title(DeviceProfileUiTexts.Title)
            .Routes(
                "/cn/device-profiles",
                id => $"/cn/device-profiles/{id}",
                edit: id => $"/cn/device-profiles/{id}/edit");

        view.Command<SyncFromDeviceManagementCommand>().Label(DeviceProfileUiTexts.Sync).Icon(MudBlazor.Icons.Material.Filled.Sync);
        view.Command<SetDeviceKeysCommand>().Hidden();
        view.Command<ClearDeviceKeyCommand>().Hidden();
        view.Command<ReadCosemObjectCommand>().Hidden().Label(CosemUiTexts.ReadTask);
        view.Command<ReadCosemAttributeCommand>().Hidden().Label(CosemUiTexts.ReadAttributeTask);
        view.Command<ReadCosemObjectListCommand>().Hidden().Label(CosemUiTexts.DiscoverTask);
        view.Command<WriteCosemObjectCommand>().Hidden().Label(CosemUiTexts.WriteTask);
        view.Command<SendCosemRequestCommand>().Hidden().Label(CosemUiTexts.SendTask);
        view.Command<ClearDeviceConnectionProfileCommand>()
            .Label(DeviceProfileUiTexts.ClearConnectionProfile)
            .Icon(MudBlazor.Icons.Material.Outlined.LinkOff)
            .AppliesWhen<DeviceProfileQueryResponse>(profile => profile.ConnectionProfileSource == ValueSource.Own);

        view.Detail<DeviceProfileQueryResponse>(detail =>
        {
            detail.Title(x => x.DeviceIdText);
            detail.Field(x => x.DeviceIdText).Link(profile => $"/dm/devices/{profile.DeviceId}");
            detail.Field(x => x.ConnectionProfileName).Link(profile => profile.EffectiveConnectionProfileId is { } id
                ? $"/cn/connection-profiles/{id}"
                : "/cn/connection-profiles");

            // Status shows the pending reason beside it (its value text), so the reason shows only while Pending.
            detail.Field(x => x.Status).Component<DeviceProfileStatusValue>();
            detail.Field(x => x.PendingReason).Hidden();

            // The keys and where each comes from are the keys section's, beside its Clear buttons.
            detail.Field(x => x.EncryptionKeySet).Hidden();
            detail.Field(x => x.AuthenticationKeySet).Hidden();
            detail.Field(x => x.MasterKeySet).Hidden();
        });
        view.List<GetDeviceProfileListItem>(list =>
        {
            list.Title(x => x.DeviceIdText).SearchPlaceholder(DeviceProfileUiTexts.SearchPlaceholder);
            list.Field(x => x.Status).Component<DeviceProfileStatusValue>();
            list.Field(x => x.EncryptionKeySource).Label(DeviceProfileTexts.EncryptionKeySet.Label);
            list.Field(x => x.AuthenticationKeySource).Label(DeviceProfileTexts.AuthenticationKeySet.Label);
            list.Field(x => x.MasterKeySource).Label(DeviceProfileTexts.MasterKeySet.Label);
        });
        view.Form<UpdateDeviceProfileCommand>(form => form.Title(DeviceProfileUiTexts.EditTitle));

        view.Slot<DeviceProfileKeysSlot>(SerginViewSlot.DetailEntities);
    }
}
