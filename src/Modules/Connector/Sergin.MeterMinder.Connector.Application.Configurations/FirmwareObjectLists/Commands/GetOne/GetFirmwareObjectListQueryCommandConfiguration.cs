using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists.Commands.GetOne;

internal sealed class GetFirmwareObjectListQueryCommandConfiguration : ICommandConfiguration<GetFirmwareObjectListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareObjectListQueryCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Read);
}
