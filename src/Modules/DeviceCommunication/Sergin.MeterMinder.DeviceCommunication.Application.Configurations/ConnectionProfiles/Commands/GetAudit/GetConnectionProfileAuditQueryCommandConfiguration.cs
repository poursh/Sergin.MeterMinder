using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles.Commands.GetAudit;

internal sealed class GetConnectionProfileAuditQueryCommandConfiguration : ICommandConfiguration<GetConnectionProfileAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionProfileAuditQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Read);
}
