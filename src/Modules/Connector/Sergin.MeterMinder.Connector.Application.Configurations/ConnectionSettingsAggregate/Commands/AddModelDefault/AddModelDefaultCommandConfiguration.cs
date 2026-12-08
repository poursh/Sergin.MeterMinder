using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.AddModelDefault;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.AddModelDefault;

internal sealed class AddModelDefaultCommandConfiguration : ICommandConfiguration<AddModelDefaultCommand>
{
    public void Configure(CommandConfigurationBuilder<AddModelDefaultCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Manage);
}
