using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.AddModelDefault;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles.Commands.AddModelDefault;

internal sealed class AddModelDefaultCommandConfiguration : ICommandConfiguration<AddModelDefaultCommand>
{
    public void Configure(CommandConfigurationBuilder<AddModelDefaultCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Manage);
}
