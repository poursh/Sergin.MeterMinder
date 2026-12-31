using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Setting the clock or switching the disconnect control is its own right; reading does not grant it. One unfinished run per profile (a meter answers one association at a time; the request table's own index
// guards across the three COSEM tasks). Not schedulable: a person sends it and watches the result.
internal sealed class WriteCosemObjectCommandConfiguration : ICommandConfiguration<WriteCosemObjectCommand>
{
    public void Configure(CommandConfigurationBuilder<WriteCosemObjectCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemWrite)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
