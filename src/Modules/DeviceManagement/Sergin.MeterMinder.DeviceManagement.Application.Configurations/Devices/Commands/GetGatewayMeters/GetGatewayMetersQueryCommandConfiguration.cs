using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices.Commands.GetGatewayMeters;

internal sealed class GetGatewayMetersQueryCommandConfiguration : ICommandConfiguration<GetGatewayMetersQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetGatewayMetersQueryCommand> builder) =>
        builder.RequirePermissions(DevicePermissions.Read).NotShown(x => x.GatewayId);
}
