using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Free-form requests reach any object with any operation, so they need their own right, meant for engineers. One unfinished run per profile (a meter answers one association at a time; the request table's own index
// guards across the three COSEM tasks). Not schedulable: a person sends it and watches the result.
internal sealed class SendCosemRequestCommandConfiguration : ICommandConfiguration<SendCosemRequestCommand>
{
    public void Configure(CommandConfigurationBuilder<SendCosemRequestCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemFreeForm)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
