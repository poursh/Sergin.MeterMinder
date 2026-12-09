using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetAudit;

/// <summary>A connection profile's audit stamps — the detail page's information dialog.</summary>
public sealed record GetConnectionProfileAuditQueryCommand(ConnectionProfileId Id)
    : IQuery<AuditInfo>, IAuditQuery<ConnectionProfile, ConnectionProfileId>;
