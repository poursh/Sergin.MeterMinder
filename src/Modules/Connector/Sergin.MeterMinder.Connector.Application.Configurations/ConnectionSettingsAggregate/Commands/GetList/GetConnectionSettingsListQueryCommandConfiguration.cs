using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.GetList;

internal sealed class GetConnectionSettingsListQueryCommandConfiguration : ICommandConfiguration<GetConnectionSettingsListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionSettingsListQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Read);
}
