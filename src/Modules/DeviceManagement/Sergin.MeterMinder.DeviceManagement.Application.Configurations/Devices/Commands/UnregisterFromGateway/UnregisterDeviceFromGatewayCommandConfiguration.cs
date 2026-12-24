using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices.Commands.UnregisterFromGateway;

internal sealed class UnregisterDeviceFromGatewayCommandConfiguration : ICommandConfiguration<UnregisterDeviceFromGatewayCommand>
{
    public void Configure(CommandConfigurationBuilder<UnregisterDeviceFromGatewayCommand> builder) =>
        builder.RequirePermissions(DevicePermissions.Update);
}
