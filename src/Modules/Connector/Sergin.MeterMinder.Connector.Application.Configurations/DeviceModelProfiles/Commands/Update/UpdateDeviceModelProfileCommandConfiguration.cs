using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles.Commands.Update;

internal sealed class UpdateDeviceModelProfileCommandConfiguration : ICommandConfiguration<UpdateDeviceModelProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateDeviceModelProfileCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Update);
}
