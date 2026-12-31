using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetGatewayAddress;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.SetGatewayAddress;

// Both values are NotShown, so to the type guard and the generated views the command is a transition with only its id.
internal sealed class SetGatewayAddressCommandConfiguration : ICommandConfiguration<SetGatewayAddressCommand>
{
    public void Configure(CommandConfigurationBuilder<SetGatewayAddressCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Update)
            .NotShown(x => x.NetworkId)
            .NotShown(x => x.PhysicalAddressHex);
}
