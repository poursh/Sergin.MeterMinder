using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;

public interface IGetDeviceProfileQueryRepository
{
    Task<Versioned<DeviceProfileQueryResponse>?> GetDeviceProfileById(DeviceProfileId id, CancellationToken cancellationToken = default);

    /// <summary>The live profile of the device DeviceManagement knows by <paramref name="dmDeviceId"/>; null when none is open.</summary>
    Task<Versioned<DeviceProfileQueryResponse>?> GetDeviceProfileByDevice(Guid dmDeviceId, CancellationToken cancellationToken = default);
}
