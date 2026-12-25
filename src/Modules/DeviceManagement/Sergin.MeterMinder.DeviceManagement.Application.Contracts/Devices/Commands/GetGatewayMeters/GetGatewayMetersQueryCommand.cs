using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;

/// <summary>
/// The live meters registered under a gateway that the caller can see, by device id, and how many more there are.
/// Not found when the gateway itself is out of the caller's reach; empty for a device that is no gateway.
/// </summary>
public sealed record GetGatewayMetersQueryCommand(DeviceIntenralId GatewayId) : IQuery<GatewayMetersResponse>, ICollectionTarget<Device>;
