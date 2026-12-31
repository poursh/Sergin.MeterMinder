using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;

/// <summary>
/// Names the meter, enters its system title and chooses its connection profile. A null name keeps the stored one (a name is
/// never cleared); a null or blank title keeps the stored one (16 hex digits otherwise, refused where the device's standard
/// derives the title from the name); a null connection profile inherits the model's.
/// </summary>
public sealed record UpdateDeviceProfileCommand(
    DeviceProfileId Id,
    LogicalDeviceName? LogicalDeviceName,
    string? SystemTitleHex,
    ConnectionProfileId? ConnectionProfileId)
    : ICommand<UpdateDeviceProfileCommandResponse>, IUpdateCommand<DeviceProfile, DeviceProfileId>;
