using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices.Commands.RegisterUnderGateway;

internal sealed class RegisterDeviceUnderGatewayCommandConfiguration : ICommandConfiguration<RegisterDeviceUnderGatewayCommand>
{
    public void Configure(CommandConfigurationBuilder<RegisterDeviceUnderGatewayCommand> builder) =>
        builder.RequirePermissions(DevicePermissions.Update).NotShown(x => x.GatewayId);
}
