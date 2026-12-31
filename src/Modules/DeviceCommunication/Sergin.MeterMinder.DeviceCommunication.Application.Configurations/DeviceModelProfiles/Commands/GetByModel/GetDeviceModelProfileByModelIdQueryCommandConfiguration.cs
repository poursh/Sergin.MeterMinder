using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.GetByModel;

internal sealed class GetDeviceModelProfileByModelIdQueryCommandConfiguration : ICommandConfiguration<GetDeviceModelProfileByModelIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceModelProfileByModelIdQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read).NotShown(command => command.DmDeviceModelId);
}
