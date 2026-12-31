using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The latest successful Get of each attribute of one COSEM object (<c>ClassId</c> and <c>Obis</c>) on a device profile: for each attribute index
/// the newest finished answer, whichever way the OBIS was spelled when it was requested. Requires
/// <c>permission.dc.devices.cosem-read</c>, and the profile's device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record GetCosemObjectValuesQueryCommand(DeviceProfileId Id, ushort ClassId, string Obis)
    : IQuery<CosemObjectValuesResponse>, IEntityViewQuery<DeviceProfile, DeviceProfileId>;

/// <summary>The latest answers of one object, one per attribute that has been read, by attribute index.</summary>
public sealed record CosemObjectValuesResponse(IReadOnlyList<CosemAttributeValue> Values);

/// <summary>The newest successful Get of attribute <c>Index</c>: the meter's answer as XML and when it was completed.</summary>
public sealed record CosemAttributeValue(byte Index, string ResultXml, DateTime CompletedAtUtc);
