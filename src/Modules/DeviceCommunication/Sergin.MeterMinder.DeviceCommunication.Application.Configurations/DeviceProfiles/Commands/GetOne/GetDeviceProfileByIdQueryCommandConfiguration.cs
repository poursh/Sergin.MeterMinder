using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.GetOne;

internal sealed class GetDeviceProfileByIdQueryCommandConfiguration : ICommandConfiguration<GetDeviceProfileByIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceProfileByIdQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read);
}
