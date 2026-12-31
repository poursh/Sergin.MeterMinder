using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetByModel;

public interface IGetDeviceModelProfileByModelQueryRepository
{
    /// <summary>The live model profile of the model DeviceManagement knows by <paramref name="dmDeviceModelId"/>, with its inheriting device count; null when none is open.</summary>
    Task<Versioned<DeviceModelConnectionResponse>?> GetDeviceModelProfileByModel(Guid dmDeviceModelId, CancellationToken cancellationToken = default);
}
