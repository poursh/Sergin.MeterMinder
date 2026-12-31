using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;

/// <summary>
/// Chooses the device standard a model's devices follow and the connection profile they take unless they name another
/// (null: the default record). Requires <c>permission.dc.device-model-profiles.update</c>, and the version the page holds.
/// Every device profile on the model is judged again in the same save; no device is renamed.
/// </summary>
public sealed record UpdateDeviceModelProfileCommand(
    DeviceModelProfileId Id,
    DeviceStandardCode Standard,
    ConnectionProfileId? ConnectionProfileId)
    : ICommand<UpdateDeviceModelProfileCommandResponse>, IUpdateCommand<DeviceModelProfile, DeviceModelProfileId>;
