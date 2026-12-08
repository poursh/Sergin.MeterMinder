using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.Create;

internal sealed class CreateConnectionSettingsCommandConfiguration : ICommandConfiguration<CreateConnectionSettingsCommand>
{
    public void Configure(CommandConfigurationBuilder<CreateConnectionSettingsCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Manage);
}
