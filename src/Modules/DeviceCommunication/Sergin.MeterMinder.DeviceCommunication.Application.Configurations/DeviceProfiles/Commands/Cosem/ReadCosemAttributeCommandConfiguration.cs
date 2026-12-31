using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Reading an attribute is the same right as reading a catalog object. One unfinished run per profile. Not schedulable. The
// selections are NotShown: the COSEM page builds them from its own date, row and meter fields, no generated form shows them.
internal sealed class ReadCosemAttributeCommandConfiguration : ICommandConfiguration<ReadCosemAttributeCommand>
{
    public void Configure(CommandConfigurationBuilder<ReadCosemAttributeCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .NotShown(x => x.Selection)
            .NotShown(x => x.MeterSelection)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
