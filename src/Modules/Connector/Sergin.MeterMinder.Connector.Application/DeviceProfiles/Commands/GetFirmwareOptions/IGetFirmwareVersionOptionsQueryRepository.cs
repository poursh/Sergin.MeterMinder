using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetFirmwareOptions;

public interface IGetFirmwareVersionOptionsQueryRepository
{
    /// <summary>The live copies of firmware versions, ordered by the model's name then the version.</summary>
    Task<IReadOnlyList<FirmwareVersionOption>> GetFirmwareVersionOptionsAsync(CancellationToken cancellationToken = default);
}
