using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Reading an object of the standard's catalog is its own right, apart from setting one. One unfinished run per profile (a meter answers one association at a time; the request table's own index
// guards across the three COSEM tasks). Not schedulable: a person sends it and watches the result.
internal sealed class ReadCosemObjectCommandConfiguration : ICommandConfiguration<ReadCosemObjectCommand>
{
    public void Configure(CommandConfigurationBuilder<ReadCosemObjectCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
