using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles.Commands.GetList;

internal sealed class GetDeviceModelProfileListQueryCommandConfiguration : ICommandConfiguration<GetDeviceModelProfileListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceModelProfileListQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
