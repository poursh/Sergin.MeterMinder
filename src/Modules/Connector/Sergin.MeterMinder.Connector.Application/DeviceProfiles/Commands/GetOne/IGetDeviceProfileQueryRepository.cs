using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetOne;

public interface IGetDeviceProfileQueryRepository
{
    Task<Versioned<DeviceProfileQueryResponse>?> GetDeviceProfileById(DeviceProfileId id, CancellationToken cancellationToken = default);
}
