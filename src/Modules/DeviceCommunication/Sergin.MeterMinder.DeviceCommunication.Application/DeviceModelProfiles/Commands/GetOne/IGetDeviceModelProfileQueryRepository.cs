using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetOne;

public interface IGetDeviceModelProfileQueryRepository
{
    Task<Versioned<DeviceModelProfileQueryResponse>?> GetDeviceModelProfileById(DeviceModelProfileId id, CancellationToken cancellationToken = default);
}
