using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Discovery reads, so it takes the read right. One unfinished run per profile. Not schedulable.
internal sealed class ReadCosemObjectListCommandConfiguration : ICommandConfiguration<ReadCosemObjectListCommand>
{
    public void Configure(CommandConfigurationBuilder<ReadCosemObjectListCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
