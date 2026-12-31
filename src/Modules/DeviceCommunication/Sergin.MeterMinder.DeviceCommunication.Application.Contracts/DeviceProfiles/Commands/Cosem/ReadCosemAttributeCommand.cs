using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Reads any one COSEM attribute from a meter, named by class id, OBIS code and attribute index, with no catalog entry. A
/// plain Get, unless <paramref name="Selection"/> is given: an attribute that needs selective access (the profile generic
/// buffer) is read only with one, by date range or by entry range, and any other attribute is refused one. An
/// attribute the device's standard reads by meter takes <paramref name="MeterSelection"/> alone. A task on one
/// device profile, at most one unfinished per profile. Requires <c>permission.dc.devices.cosem-read</c>, and the device in the
/// caller's reach in DeviceManagement.
/// </summary>
public sealed record ReadCosemAttributeCommand(DeviceProfileId Id, ushort ClassId, string Obis, byte Index, CosemSelection? Selection = null, CosemMeterSelection? MeterSelection = null) : ITaskCommand<DeviceProfile, DeviceProfileId>;
