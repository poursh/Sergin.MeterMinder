using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;

/// <summary>
/// The live firmware versions, ordered by model then version, for the device profile list's firmware filter. Requires
/// <c>permission.cn.devices.read</c>.
/// </summary>
public sealed record GetFirmwareVersionOptionsQueryCommand : IQuery<IReadOnlyList<FirmwareVersionOption>>, ICollectionTarget<DeviceProfile>;
