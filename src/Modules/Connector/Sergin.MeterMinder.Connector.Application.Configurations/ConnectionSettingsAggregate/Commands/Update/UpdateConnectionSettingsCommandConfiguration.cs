using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Update;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.Update;

internal sealed class UpdateConnectionSettingsCommandConfiguration : ICommandConfiguration<UpdateConnectionSettingsCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateConnectionSettingsCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Manage);
}
