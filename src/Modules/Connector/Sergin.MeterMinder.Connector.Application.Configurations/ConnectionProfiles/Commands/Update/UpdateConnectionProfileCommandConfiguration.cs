using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Update;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles.Commands.Update;

internal sealed class UpdateConnectionProfileCommandConfiguration : ICommandConfiguration<UpdateConnectionProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateConnectionProfileCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Manage);
}
