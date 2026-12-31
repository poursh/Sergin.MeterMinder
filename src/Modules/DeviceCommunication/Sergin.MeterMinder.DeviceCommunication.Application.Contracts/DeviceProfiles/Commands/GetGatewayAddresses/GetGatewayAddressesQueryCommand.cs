using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;

/// <summary>
/// The addresses of the meters under a gateway, by DeviceManagement's id for the gateway, in the order of the meters' device ids.
/// Only meters the caller reaches in DeviceManagement; not found when the gateway itself is out of reach. Typed to the unscoped
/// profile so the pipeline checks the read right on any scope; the handler then checks it on the current scope.
/// </summary>
public sealed record GetGatewayAddressesQueryCommand(Guid GatewayDeviceId)
    : IQuery<IReadOnlyList<GatewayAddressItem>>, ICollectionTarget<DeviceProfile>;
