using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetGatewayAddress;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;

/// <summary>
/// The device profiles' generated views. A profile is opened by its device, never created by hand, so there is no create
/// route: Sync from Device Management (<see cref="SyncFromDeviceManagementCommand"/>, a task over the collection) is the
/// list's header action, which starts a run in the current scope, with Schedule… and Schedules beside it. The list shows what
/// the device uses: the effective connection profile and where it comes from, and each key as Own, From model or Not set. A
/// profile is shown and edited in the Connection panel on its device's page (<c>DeviceConnectionPanel</c>), so the detail and
/// edit routes are redirects (<c>DeviceProfileDetailPage</c>); Set keys, Clear key and their password counterparts are hidden from the
/// generated actions because the panel sends them, and Set gateway address with them. The three COSEM request tasks are hidden too: the COSEM commands page sends them.
/// </summary>
internal sealed class DeviceProfileViewConfiguration : IAggregateViewConfiguration<DeviceProfile>
{
    public void Configure(AggregateViewBuilder<DeviceProfile> view)
    {
        // The detail and edit routes stay declared: the list's rows link to the detail route, and the view guard demands a routable
        // component for every declared route (the edit route needs an update command, hence the Form below). Both routes are
        // served by the redirect page to the device's DeviceManagement page.
        view.Title(DeviceProfileUiTexts.Title)
            .Routes(
                "/dc/device-profiles",
                id => $"/dc/device-profiles/{id}",
                edit: id => $"/dc/device-profiles/{id}/edit");

        view.Command<SyncFromDeviceManagementCommand>().Label(DeviceProfileUiTexts.Sync).Icon(MudBlazor.Icons.Material.Filled.Sync);
        view.Command<SetDeviceKeysCommand>().Hidden();
        view.Command<ClearDeviceKeyCommand>().Hidden();
        view.Command<SetDevicePasswordCommand>().Hidden();
        view.Command<ClearDevicePasswordCommand>().Hidden();
        view.Command<SetGatewayAddressCommand>().Hidden();
        view.Command<ReadCosemObjectCommand>().Hidden().Label(CosemUiTexts.ReadTask);
        view.Command<ReadCosemAttributeCommand>().Hidden().Label(CosemUiTexts.ReadAttributeTask);
        view.Command<ReadCosemObjectListCommand>().Hidden().Label(CosemUiTexts.DiscoverTask);
        view.Command<ReadDeviceFirmwareCommand>().Hidden().Label(CosemUiTexts.ReadFirmwareTask);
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
                ? $"/dc/connection-profiles/{id}"
                : "/dc/connection-profiles");

            // Status shows the pending reason beside it (its value text), so the reason shows only while Pending.
            detail.Field(x => x.Status).Component<DeviceProfileStatusValue>();
            detail.Field(x => x.PendingReason).Hidden();

            // The keys and where each comes from are the keys section's, beside its Clear buttons.
            detail.Field(x => x.EncryptionKeySet).Hidden();
            detail.Field(x => x.AuthenticationKeySet).Hidden();
            detail.Field(x => x.MasterKeySet).Hidden();

            // The Connection panel's, on the device's page.
            detail.Field(x => x.ObjectListState).Hidden();
        });
        view.List<GetDeviceProfileListItem>(list =>
        {
            list.Title(x => x.DeviceIdText).SearchPlaceholder(DeviceProfileUiTexts.SearchPlaceholder);
            list.Field(x => x.Status).Component<DeviceProfileStatusValue>();
            list.Field(x => x.EncryptionKeySource).Label(DeviceProfileTexts.EncryptionKeySet.Label);
            list.Field(x => x.AuthenticationKeySource).Label(DeviceProfileTexts.AuthenticationKeySet.Label);
            list.Field(x => x.MasterKeySource).Label(DeviceProfileTexts.MasterKeySet.Label);
            list.Filter(DeviceProfileListFields.ExpectedFirmwareId, typeof(DeviceExpectedFirmwareFilter));
            list.Filter(DeviceProfileListFields.ObjectListDiffers, typeof(DeviceObjectListDiffersFilter));
        });
        view.Form<UpdateDeviceProfileCommand>(form => form.Title(DeviceProfileUiTexts.EditTitle));
    }
}
