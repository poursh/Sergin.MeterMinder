using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles.Commands.GetOne;

internal sealed class GetDeviceModelProfileByIdQueryCommandConfiguration : ICommandConfiguration<GetDeviceModelProfileByIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceModelProfileByIdQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
