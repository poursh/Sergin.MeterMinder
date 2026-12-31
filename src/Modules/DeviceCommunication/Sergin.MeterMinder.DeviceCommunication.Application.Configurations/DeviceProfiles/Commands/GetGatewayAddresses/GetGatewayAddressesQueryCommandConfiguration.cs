using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.GetGatewayAddresses;

internal sealed class GetGatewayAddressesQueryCommandConfiguration : ICommandConfiguration<GetGatewayAddressesQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetGatewayAddressesQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Read).NotShown(x => x.GatewayDeviceId);
}
