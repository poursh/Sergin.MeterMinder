using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.RemoveModelDefault;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.RemoveModelDefault;

internal sealed class RemoveModelDefaultCommandConfiguration : ICommandConfiguration<RemoveModelDefaultCommand>
{
    public void Configure(CommandConfigurationBuilder<RemoveModelDefaultCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Manage);
}
