using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetAudit;

public interface IGetDeviceModelProfileAuditQueryRepository
{
    Task<AuditInfo?> GetDeviceModelProfileAuditAsync(DeviceModelProfileId id, CancellationToken cancellationToken = default);
}
