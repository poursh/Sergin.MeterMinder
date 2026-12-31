using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// A free-form COSEM request, for engineers: Get, Set or Action on any object, by class id, OBIS code (<c>A-B:C.D.E.F</c> or
/// dotted) and attribute or method index. <see cref="ValueXml"/> is one GXDLMS data element: required for Set, optional for
/// Action, refused for Get. A task on one device profile, at most one unfinished per profile. Requires
/// <c>permission.dc.devices.cosem-free-form</c>, and the device in the caller's reach in DeviceManagement.
/// </summary>
public sealed record SendCosemRequestCommand(
    DeviceProfileId Id,
    CosemOperation Operation,
    ushort ClassId,
    string Obis,
    byte Index,
    string? ValueXml)
    : ITaskCommand<DeviceProfile, DeviceProfileId>;
