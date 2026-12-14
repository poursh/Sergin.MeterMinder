using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Reading an attribute is the same right as reading a catalog object. One unfinished run per profile. Not schedulable.
internal sealed class ReadCosemAttributeCommandConfiguration : ICommandConfiguration<ReadCosemAttributeCommand>
{
    public void Configure(CommandConfigurationBuilder<ReadCosemAttributeCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .Task(task => task.OnePerRecord().InactivityTimeout(TimeSpan.FromMinutes(5)));
}
