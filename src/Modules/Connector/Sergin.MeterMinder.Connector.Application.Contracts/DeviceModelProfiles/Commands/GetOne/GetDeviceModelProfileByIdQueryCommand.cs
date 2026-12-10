using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetOne;

public sealed record GetDeviceModelProfileByIdQueryCommand(DeviceModelProfileId Id)
    : IQuery<DeviceModelProfileQueryResponse>, IGetOneQuery<DeviceModelProfile, DeviceModelProfileId>;
