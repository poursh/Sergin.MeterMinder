using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.GetFirmwareOptions;

internal sealed class GetFirmwareVersionOptionsQueryCommandConfiguration : ICommandConfiguration<GetFirmwareVersionOptionsQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareVersionOptionsQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read);
}
