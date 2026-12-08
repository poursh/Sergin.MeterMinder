using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetAudit;

/// <summary>A connection settings record's audit stamps — the detail page's information dialog.</summary>
public sealed record GetConnectionSettingsAuditQueryCommand(ConnectionSettingsId Id)
    : IQuery<AuditInfo>, IAuditQuery<ConnectionSettings, ConnectionSettingsId>;
