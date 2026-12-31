using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.GetList;

internal sealed class GetDeviceProfileListQueryCommandConfiguration : ICommandConfiguration<GetDeviceProfileListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceProfileListQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read);
}
