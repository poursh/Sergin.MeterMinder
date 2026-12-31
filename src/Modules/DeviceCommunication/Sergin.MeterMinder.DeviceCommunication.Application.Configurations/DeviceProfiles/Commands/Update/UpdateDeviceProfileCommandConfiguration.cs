using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Update;

internal sealed class UpdateDeviceProfileCommandConfiguration : ICommandConfiguration<UpdateDeviceProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateDeviceProfileCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Update);
}
