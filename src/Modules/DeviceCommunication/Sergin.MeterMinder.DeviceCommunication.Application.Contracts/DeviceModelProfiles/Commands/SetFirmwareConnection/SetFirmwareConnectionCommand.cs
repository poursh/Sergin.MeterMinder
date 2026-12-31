using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetFirmwareConnection;

/// <summary>
/// Names the connection profile the devices expecting one of the model's firmware versions are read with, unless they name
/// another themselves. The version must be a live one of this model. Requires <c>permission.dc.device-model-profiles.update</c>,
/// and the version the page holds.
/// </summary>
/// <remarks>A transition with its two ids <c>NotShown</c>: hidden in the generated views, sent by the model's Connection panel.</remarks>
public sealed record SetFirmwareConnectionCommand(
    DeviceModelProfileId Id,
    FirmwareVersionReference FirmwareVersionId,
    ConnectionProfileId ConnectionProfileId)
    : ICommand<SetFirmwareConnectionCommandResponse>, ITransitionCommand<DeviceModelProfile, DeviceModelProfileId>;
