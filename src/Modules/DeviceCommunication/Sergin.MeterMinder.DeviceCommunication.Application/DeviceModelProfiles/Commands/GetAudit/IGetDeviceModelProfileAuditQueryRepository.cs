using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetAudit;

public interface IGetDeviceModelProfileAuditQueryRepository
{
    Task<AuditInfo?> GetDeviceModelProfileAuditAsync(DeviceModelProfileId id, CancellationToken cancellationToken = default);
}
