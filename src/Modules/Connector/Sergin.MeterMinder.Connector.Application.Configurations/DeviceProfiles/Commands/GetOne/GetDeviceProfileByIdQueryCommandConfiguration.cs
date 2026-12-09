using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.GetOne;

internal sealed class GetDeviceProfileByIdQueryCommandConfiguration : ICommandConfiguration<GetDeviceProfileByIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetDeviceProfileByIdQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read);
}
