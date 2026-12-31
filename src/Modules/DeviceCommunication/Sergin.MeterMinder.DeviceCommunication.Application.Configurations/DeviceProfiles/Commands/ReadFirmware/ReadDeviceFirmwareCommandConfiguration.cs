using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.ReadFirmware;

// A Get of one data object, so the COSEM read right. One unfinished run per profile. Not schedulable: every accepted
// connection already reads the firmware.
internal sealed class ReadDeviceFirmwareCommandConfiguration : ICommandConfiguration<ReadDeviceFirmwareCommand>
{
    public void Configure(CommandConfigurationBuilder<ReadDeviceFirmwareCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
