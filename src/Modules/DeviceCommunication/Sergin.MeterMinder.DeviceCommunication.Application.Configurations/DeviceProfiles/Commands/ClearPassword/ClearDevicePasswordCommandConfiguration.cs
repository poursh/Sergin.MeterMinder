using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearPassword;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.ClearPassword;

// Keys, as Set password.
internal sealed class ClearDevicePasswordCommandConfiguration : ICommandConfiguration<ClearDevicePasswordCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearDevicePasswordCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Keys);
}
