using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.Sync;

internal sealed class SyncFromDeviceManagementCommandConfiguration : ICommandConfiguration<SyncFromDeviceManagementCommand>
{
    public void Configure(CommandConfigurationBuilder<SyncFromDeviceManagementCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Update);
}
