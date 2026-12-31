using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetAudit;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.GetAudit;

internal sealed class GetDeviceProfileAuditQueryCommandConfiguration : ICommandConfiguration<GetDeviceProfileAuditQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceProfileAuditQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read);
}
