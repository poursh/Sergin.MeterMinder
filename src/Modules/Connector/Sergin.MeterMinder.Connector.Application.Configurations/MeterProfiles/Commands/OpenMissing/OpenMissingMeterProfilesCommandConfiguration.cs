using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.OpenMissing;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles.Commands.OpenMissing;

internal sealed class OpenMissingMeterProfilesCommandConfiguration : ICommandConfiguration<OpenMissingMeterProfilesCommand>
{
    public void Configure(CommandConfigurationBuilder<OpenMissingMeterProfilesCommand> builder) =>
        builder.RequirePermissions(MeterProfilePermissions.Update);
}
