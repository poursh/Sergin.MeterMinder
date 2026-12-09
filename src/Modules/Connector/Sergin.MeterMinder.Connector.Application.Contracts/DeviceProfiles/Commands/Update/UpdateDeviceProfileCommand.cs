using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Update;

/// <summary>Names the meter and chooses its connection profile. A null name keeps the stored one (a name is never cleared).</summary>
public sealed record UpdateDeviceProfileCommand(
    DeviceProfileId Id,
    LogicalDeviceName? LogicalDeviceName,
    ConnectionProfileId ConnectionProfileId)
    : ICommand<UpdateDeviceProfileCommandResponse>, IUpdateCommand<DeviceProfile, DeviceProfileId>;
