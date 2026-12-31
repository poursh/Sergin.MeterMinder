using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetAudit;

/// <summary>A device model profile's audit stamps — the detail page's information dialog.</summary>
public sealed record GetDeviceModelProfileAuditQueryCommand(DeviceModelProfileId Id)
    : IQuery<AuditInfo>, IAuditQuery<DeviceModelProfile, DeviceModelProfileId>;
