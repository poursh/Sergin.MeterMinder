using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetAudit;

public interface IGetConnectionSettingsAuditQueryRepository
{
    Task<AuditInfo?> GetConnectionSettingsAuditAsync(ConnectionSettingsId id, CancellationToken cancellationToken = default);
}
