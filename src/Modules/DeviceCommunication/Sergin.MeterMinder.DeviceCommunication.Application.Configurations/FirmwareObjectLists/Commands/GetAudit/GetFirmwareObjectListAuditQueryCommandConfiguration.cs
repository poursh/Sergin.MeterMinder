using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.GetAudit;

internal sealed class GetFirmwareObjectListAuditQueryCommandConfiguration : ICommandConfiguration<GetFirmwareObjectListAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareObjectListAuditQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
