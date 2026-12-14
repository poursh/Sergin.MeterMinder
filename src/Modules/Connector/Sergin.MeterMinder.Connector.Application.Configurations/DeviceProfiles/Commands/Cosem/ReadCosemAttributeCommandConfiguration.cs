using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Reading an attribute is the same right as reading a catalog object. One unfinished run per profile. Not schedulable. The
// selection is NotShown: the COSEM page builds it from its own date and row fields, no generated form shows it.
internal sealed class ReadCosemAttributeCommandConfiguration : ICommandConfiguration<ReadCosemAttributeCommand>
{
    public void Configure(CommandConfigurationBuilder<ReadCosemAttributeCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .NotShown(x => x.Selection)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
