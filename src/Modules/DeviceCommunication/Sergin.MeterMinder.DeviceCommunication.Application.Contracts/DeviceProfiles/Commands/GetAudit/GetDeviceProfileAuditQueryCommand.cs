using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetAudit;

/// <summary>A device profile's audit stamps — the detail page's information dialog.</summary>
public sealed record GetDeviceProfileAuditQueryCommand(DeviceProfileId Id)
    : IQuery<AuditInfo>, IAuditQuery<DeviceProfile, DeviceProfileId>;
