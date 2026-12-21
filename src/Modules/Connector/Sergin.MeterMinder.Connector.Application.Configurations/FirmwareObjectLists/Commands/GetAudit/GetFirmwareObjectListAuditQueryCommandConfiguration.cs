using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists.Commands.GetAudit;

internal sealed class GetFirmwareObjectListAuditQueryCommandConfiguration : ICommandConfiguration<GetFirmwareObjectListAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareObjectListAuditQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
