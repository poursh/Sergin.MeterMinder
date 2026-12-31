using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;

/// <summary>
/// The profile of a DeviceManagement device, by DeviceManagement's id for it. Versioned with the profile's version. Typed to the
/// unscoped profile so the pipeline checks the read right on any scope; the handler then checks it on the device's scope.
/// </summary>
public sealed record GetDeviceProfileByDeviceIdQueryCommand(Guid DmDeviceId) : IQuery<DeviceProfileQueryResponse>, ICollectionTarget<DeviceProfile>;
