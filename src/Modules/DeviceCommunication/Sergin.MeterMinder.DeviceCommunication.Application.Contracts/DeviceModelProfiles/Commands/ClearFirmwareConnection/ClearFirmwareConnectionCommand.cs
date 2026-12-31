using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearFirmwareConnection;

/// <summary>
/// Drops a firmware version's own connection profile, so its devices take the model's again. One not held changes nothing.
/// Requires <c>permission.dc.device-model-profiles.update</c>, and the version the page holds.
/// </summary>
/// <remarks>A transition with its version id <c>NotShown</c>: hidden in the generated views, sent by the model's Connection panel.</remarks>
public sealed record ClearFirmwareConnectionCommand(DeviceModelProfileId Id, FirmwareVersionReference FirmwareVersionId)
    : ICommand<ClearFirmwareConnectionCommandResponse>, ITransitionCommand<DeviceModelProfile, DeviceModelProfileId>;
