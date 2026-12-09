using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.OpenMissing;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.OpenMissing;

internal sealed class OpenMissingDeviceProfilesCommandConfiguration : ICommandConfiguration<OpenMissingDeviceProfilesCommand>
{
    public void Configure(CommandConfigurationBuilder<OpenMissingDeviceProfilesCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Update);
}
