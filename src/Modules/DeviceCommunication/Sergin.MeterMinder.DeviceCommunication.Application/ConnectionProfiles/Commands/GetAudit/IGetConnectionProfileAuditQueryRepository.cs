using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetAudit;

public interface IGetConnectionProfileAuditQueryRepository
{
    Task<AuditInfo?> GetConnectionProfileAuditAsync(ConnectionProfileId id, CancellationToken cancellationToken = default);
}
