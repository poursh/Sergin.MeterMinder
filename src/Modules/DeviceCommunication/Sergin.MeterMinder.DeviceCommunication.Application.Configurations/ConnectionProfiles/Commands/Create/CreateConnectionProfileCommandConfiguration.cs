using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles.Commands.Create;

internal sealed class CreateConnectionProfileCommandConfiguration : ICommandConfiguration<CreateConnectionProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<CreateConnectionProfileCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Manage);
}
