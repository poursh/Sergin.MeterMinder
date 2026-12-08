using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetAudit;

/// <summary>A meter profile's audit stamps — the detail page's information dialog.</summary>
public sealed record GetMeterProfileAuditQueryCommand(MeterProfileId Id)
    : IQuery<AuditInfo>, IAuditQuery<MeterProfile, MeterProfileId>;
