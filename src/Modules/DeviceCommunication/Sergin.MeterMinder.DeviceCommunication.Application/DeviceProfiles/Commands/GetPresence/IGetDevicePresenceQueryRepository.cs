using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetPresence;

public interface IGetDevicePresenceQueryRepository
{
    /// <summary>
    /// The state of the live profile of this DeviceManagement device; null when none is open. The gateway's state is as stored,
    /// whoever asks: the caller decides whether the person may see it.
    /// </summary>
    Task<DevicePresenceQueryResponse?> GetDevicePresenceAsync(Guid dmDeviceId, CancellationToken cancellationToken = default);
}
