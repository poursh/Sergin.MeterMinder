using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.GetByDevice;

internal sealed class GetDeviceProfileByDeviceIdQueryCommandConfiguration : ICommandConfiguration<GetDeviceProfileByDeviceIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceProfileByDeviceIdQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read).NotShown(command => command.DmDeviceId);
}
