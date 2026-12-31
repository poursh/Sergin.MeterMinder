using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Sync;

internal sealed class SyncFromDeviceManagementCommandConfiguration : ICommandConfiguration<SyncFromDeviceManagementCommand>
{
    public void Configure(CommandConfigurationBuilder<SyncFromDeviceManagementCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Update)
            .Task(task => task
                // Progress is reported per page; the one save at the end reports nothing while it runs, and on a large fleet
                // it can take minutes.
                .InactivityTimeout(TimeSpan.FromMinutes(15))
                // A nightly run catches up with event deliveries that were lost.
                .Schedulable());
}
