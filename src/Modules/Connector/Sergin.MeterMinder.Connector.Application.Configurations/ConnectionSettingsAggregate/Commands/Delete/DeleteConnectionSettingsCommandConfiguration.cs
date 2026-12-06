using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Delete;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.Delete;

internal sealed class DeleteConnectionSettingsCommandConfiguration : ICommandConfiguration<DeleteConnectionSettingsCommand>
{
    public void Configure(CommandConfigurationBuilder<DeleteConnectionSettingsCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Manage);
}
