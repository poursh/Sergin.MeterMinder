using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.GetPresence;

internal sealed class GetDevicePresenceQueryCommandConfiguration : ICommandConfiguration<GetDevicePresenceQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDevicePresenceQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read).NotShown(command => command.DmDeviceId);
}
