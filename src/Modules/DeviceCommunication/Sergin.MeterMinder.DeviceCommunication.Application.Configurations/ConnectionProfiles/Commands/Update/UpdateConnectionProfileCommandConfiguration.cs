using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Update;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles.Commands.Update;

internal sealed class UpdateConnectionProfileCommandConfiguration : ICommandConfiguration<UpdateConnectionProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateConnectionProfileCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Manage);
}
