using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;

/// <summary>A firmware version's object list's audit stamps. Not found as the list itself is. Requires <c>permission.dc.device-model-profiles.read</c>.</summary>
public sealed record GetFirmwareObjectListAuditQueryCommand(FirmwareVersionReference Id)
    : IQuery<AuditInfo>, IAuditQuery<FirmwareObjectList, FirmwareVersionReference>;
