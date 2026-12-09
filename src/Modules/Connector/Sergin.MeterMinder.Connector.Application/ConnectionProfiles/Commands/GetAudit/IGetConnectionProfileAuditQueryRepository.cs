using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetAudit;

public interface IGetConnectionProfileAuditQueryRepository
{
    Task<AuditInfo?> GetConnectionProfileAuditAsync(ConnectionProfileId id, CancellationToken cancellationToken = default);
}
