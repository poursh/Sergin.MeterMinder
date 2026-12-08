using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles.Commands.GetAudit;

internal sealed class GetMeterProfileAuditQueryCommandConfiguration : ICommandConfiguration<GetMeterProfileAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetMeterProfileAuditQueryCommand> builder) =>
        builder.RequirePermissions(MeterProfilePermissions.Read);
}
