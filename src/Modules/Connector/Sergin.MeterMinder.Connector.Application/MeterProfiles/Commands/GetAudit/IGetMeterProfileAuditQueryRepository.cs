using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetAudit;

public interface IGetMeterProfileAuditQueryRepository
{
    Task<AuditInfo?> GetMeterProfileAuditAsync(MeterProfileId id, CancellationToken cancellationToken = default);
}
