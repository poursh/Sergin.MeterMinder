using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// What the COSEM commands page shows about one DeviceManagement device: its id text, its live device profile (if any) and
/// the keys of its standard's catalog. Requires <c>permission.dc.devices.cosem-read</c>; the device must be in the caller's
/// reach in DeviceManagement, else the answer is not found. Untyped: it names a DeviceManagement device, not a profile.
/// </summary>
public sealed record GetCosemPageQueryCommand(Guid DmDeviceId) : IQuery<CosemPageResponse>;
