using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;

/// <summary>
/// Records a meter under a gateway, at the meter's version. A record in this system only: the gateway is told nothing.
/// Both devices must be within the caller's reach. Registering under the gateway the meter already has changes nothing.
/// </summary>
public sealed record RegisterDeviceUnderGatewayCommand(DeviceIntenralId Id, DeviceIntenralId GatewayId)
    : ICommand<RegisterDeviceUnderGatewayCommandResponse>, ITransitionCommand<Device, DeviceIntenralId>;
