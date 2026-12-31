using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.GetOne;

internal sealed class GetFirmwareObjectListQueryCommandConfiguration : ICommandConfiguration<GetFirmwareObjectListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareObjectListQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
