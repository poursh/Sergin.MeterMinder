using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.GetOne;

internal sealed class GetConnectionSettingsByIdQueryCommandConfiguration : ICommandConfiguration<GetConnectionSettingsByIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionSettingsByIdQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Read);
}
