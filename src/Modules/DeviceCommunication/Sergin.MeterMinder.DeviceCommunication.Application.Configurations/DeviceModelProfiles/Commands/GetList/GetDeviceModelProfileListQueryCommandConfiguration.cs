using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.GetList;

internal sealed class GetDeviceModelProfileListQueryCommandConfiguration : ICommandConfiguration<GetDeviceModelProfileListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceModelProfileListQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
