using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate.Commands.GetAudit;

internal sealed class GetConnectionSettingsAuditQueryCommandConfiguration : ICommandConfiguration<GetConnectionSettingsAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionSettingsAuditQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionSettingsPermissions.Read);
}
