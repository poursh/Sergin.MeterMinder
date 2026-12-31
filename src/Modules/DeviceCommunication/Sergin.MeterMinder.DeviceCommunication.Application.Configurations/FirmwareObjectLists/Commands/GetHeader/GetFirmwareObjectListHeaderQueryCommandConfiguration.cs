using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.GetHeader;

internal sealed class GetFirmwareObjectListHeaderQueryCommandConfiguration : ICommandConfiguration<GetFirmwareObjectListHeaderQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareObjectListHeaderQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read).NotShown(x => x.FirmwareVersionId);
}
