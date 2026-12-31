using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;

/// <summary>
/// Whether a device is connected now, by DeviceManagement's id for it: what an open page asks again and again, so it reads only
/// that. The rights are those of the read of the whole profile: typed to the unscoped profile so the pipeline checks the read right
/// on any scope; the handler then checks it on the device's scope.
/// </summary>
public sealed record GetDevicePresenceQueryCommand(Guid DmDeviceId) : IQuery<DevicePresenceQueryResponse>, ICollectionTarget<DeviceProfile>;
