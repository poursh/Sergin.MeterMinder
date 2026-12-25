using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles.Commands.GetGatewayAddresses;

internal sealed class GetGatewayAddressesQueryCommandConfiguration : ICommandConfiguration<GetGatewayAddressesQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetGatewayAddressesQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read).NotShown(x => x.GatewayDeviceId);
}
