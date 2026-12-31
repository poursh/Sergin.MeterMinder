using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetFirmwareOptions;

public interface IGetFirmwareVersionOptionsQueryRepository
{
    /// <summary>The live copies of firmware versions, ordered by the model's name then the version.</summary>
    Task<IReadOnlyList<FirmwareVersionOption>> GetFirmwareVersionOptionsAsync(CancellationToken cancellationToken = default);
}
