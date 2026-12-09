using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;

public sealed record GetDeviceProfileByIdQueryCommand(DeviceProfileId Id)
    : IQuery<DeviceProfileQueryResponse>, IGetOneQuery<DeviceProfile, DeviceProfileId>;
