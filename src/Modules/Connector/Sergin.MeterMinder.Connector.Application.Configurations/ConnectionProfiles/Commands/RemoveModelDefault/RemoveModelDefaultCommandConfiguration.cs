using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.RemoveModelDefault;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles.Commands.RemoveModelDefault;

internal sealed class RemoveModelDefaultCommandConfiguration : ICommandConfiguration<RemoveModelDefaultCommand>
{
    public void Configure(CommandConfigurationBuilder<RemoveModelDefaultCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Manage);
}
