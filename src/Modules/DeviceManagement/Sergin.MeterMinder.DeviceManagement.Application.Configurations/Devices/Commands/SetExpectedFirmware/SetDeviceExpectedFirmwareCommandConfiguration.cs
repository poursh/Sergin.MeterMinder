using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices.Commands.SetExpectedFirmware;

internal sealed class SetDeviceExpectedFirmwareCommandConfiguration : ICommandConfiguration<SetDeviceExpectedFirmwareCommand>
{
    public void Configure(CommandConfigurationBuilder<SetDeviceExpectedFirmwareCommand> builder) =>
        builder.RequirePermissions(DevicePermissions.Update).NotShown(x => x.FirmwareVersionId);
}
