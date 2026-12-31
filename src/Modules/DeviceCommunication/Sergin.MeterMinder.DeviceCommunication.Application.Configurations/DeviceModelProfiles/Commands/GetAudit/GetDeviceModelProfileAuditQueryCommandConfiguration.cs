using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.GetAudit;

internal sealed class GetDeviceModelProfileAuditQueryCommandConfiguration : ICommandConfiguration<GetDeviceModelProfileAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceModelProfileAuditQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
