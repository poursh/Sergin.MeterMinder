using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles.Commands.GetAudit;

internal sealed class GetConnectionProfileAuditQueryCommandConfiguration : ICommandConfiguration<GetConnectionProfileAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionProfileAuditQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Read);
}
