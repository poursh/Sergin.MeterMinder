using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The Discover task: reads the meter's association object_list (class 15, 0-0:40.0.0.255, attribute 2). When the Get
/// succeeds the Connector stores the list as the meter's discovered objects. A task on one device profile, at most one
/// unfinished per profile. Requires <c>permission.dc.devices.cosem-read</c>, and the device in the caller's reach in
/// DeviceManagement.
/// </summary>
public sealed record ReadCosemObjectListCommand(DeviceProfileId Id) : ITaskCommand<DeviceProfile, DeviceProfileId>;
