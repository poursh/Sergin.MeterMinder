using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;

/// <summary>
/// Takes a meter from its gateway, at the meter's version. The gateway need not be within the caller's reach. A meter under
/// no gateway is left as it is.
/// </summary>
public sealed record UnregisterDeviceFromGatewayCommand(DeviceIntenralId Id)
    : ICommand<UnregisterDeviceFromGatewayCommandResponse>, ITransitionCommand<Device, DeviceIntenralId>;
