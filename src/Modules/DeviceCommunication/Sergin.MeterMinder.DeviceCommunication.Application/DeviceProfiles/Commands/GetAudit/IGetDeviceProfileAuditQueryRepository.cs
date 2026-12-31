using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetAudit;

public interface IGetDeviceProfileAuditQueryRepository
{
    Task<AuditInfo?> GetDeviceProfileAuditAsync(DeviceProfileId id, CancellationToken cancellationToken = default);
}
