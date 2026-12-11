using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles.Commands.GetAudit;

internal sealed class GetDeviceModelProfileAuditQueryCommandConfiguration : ICommandConfiguration<GetDeviceModelProfileAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceModelProfileAuditQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
