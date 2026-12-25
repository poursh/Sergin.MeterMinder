using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.ReadProfile;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices;

/// <summary>The device's generated views: its routes, titles, the labels its commands cannot imply, and field links.</summary>
internal sealed class DeviceViewConfiguration : IAggregateViewConfiguration<Device>
{
    public void Configure(AggregateViewBuilder<Device> view)
    {
        view.Title(DeviceUiTexts.Title)
            .Routes("/dm/devices", id => $"/dm/devices/{id}", "/dm/devices/new", id => $"/dm/devices/{id}/edit");
        view.PanelKey(DeviceManagementPanelKeys.Device);

        view.Command<CreateDeviceCommand>().Label(DeviceUiTexts.New);

        // Dispatched from code until the device's pages have a picker of the model's firmware versions.
        view.Command<SetDeviceExpectedFirmwareCommand>().Hidden();

        // Dispatched from the gateway panels' own dialogs: registering needs a picker, and both must warn that the gateway is not told.
        view.Command<RegisterDeviceUnderGatewayCommand>().Hidden();
        view.Command<UnregisterDeviceFromGatewayCommand>().Hidden();

        view.Command<ReadDeviceProfileCommand>()
            .Label(DeviceUiTexts.ReadProfile)
            .Icon(Icons.Material.Outlined.Sensors);

        // The Connector's page for sending COSEM requests to the meter. DM names only the route; the link carries no
        // permission, so it shows to whoever sees the device and the page refuses on its own.
        view.Link(DeviceUiTexts.CosemCommands, Icons.Material.Outlined.SettingsRemote, id => $"/cn/devices/{id}/cosem");

        view.Command<DeleteDeviceCommand>()
            .ConfirmDelete(DeviceUiTexts.DeleteTitle, DeviceUiTexts.DeleteConfirm)
            .ConfirmDeleteMany(DeviceUiTexts.DeleteManyTitle, DeviceUiTexts.DeleteManyConfirm);

        view.Slot<DeviceOverviewSlot>(SerginViewSlot.ListOverview)
            .Slot<DeviceOverviewSummarySlot>(SerginViewSlot.ListOverviewSummary);

        view.Detail<DeviceQueryResponse>(detail =>
        {
            detail.Title(x => x.DeviceId);
            detail.Field(x => x.DeviceModelName).Link(x => $"/dm/manufacturers/{x.ManufacturerId}/models/{x.DeviceModelId}");
            detail.Field(x => x.ManufacturerName).Link(x => $"/dm/manufacturers/{x.ManufacturerId}");
            detail.Field(x => x.ReportedFirmware).WhenEmpty(DeviceUiTexts.NotReported);
            detail.Field(x => x.FirmwareState).Component<DeviceFirmwareStateValue>();

            // The Gateway/DCU panel shows it, with its link and what an unseen gateway needs said.
            detail.Field(x => x.GatewayDeviceId).Hidden();
        });

        // A device's model is a child of its manufacturer: a manufacturer picker, then that manufacturer's models.
        view.Form<CreateDeviceCommand>(form =>
        {
            form.Title(DeviceUiTexts.New);
            form.ChildPicker<Manufacturer, DeviceQueryResponse>(x => x.DeviceModelId, r => r.ManufacturerId, DeviceUiTexts.SelectManufacturerFirst);
        });
        view.Form<UpdateDeviceCommand>(form =>
        {
            form.Title(DeviceUiTexts.EditTitle);
            form.ChildPicker<Manufacturer, DeviceQueryResponse>(x => x.DeviceModelId, r => r.ManufacturerId, DeviceUiTexts.SelectManufacturerFirst);
        });

        // Scope has no list query, so the scope filter is supplied; the mismatch filter is a Text field, so its switch is too.
        view.List<GetDeviceListItem>(list =>
        {
            list.Title(x => x.DeviceId);

            // The column shows the state; what the meter said is on the detail.
            list.Field(x => x.ReportedFirmware).Hidden();
            list.Field(x => x.ReportedFirmwareAtUtc).Hidden();
            list.Field(x => x.ExpectedFirmwareId).Hidden();
            list.Filter(DeviceListFields.Kind, typeof(DeviceKindFilter));
            list.Filter(DeviceListFields.FirmwareMismatch, typeof(DeviceFirmwareMismatchFilter));
            list.Filter(DeviceListFields.ScopeId, typeof(DeviceScopeFilter)).SearchPlaceholder(DeviceUiTexts.SearchPlaceholder);
        });
    }
}
