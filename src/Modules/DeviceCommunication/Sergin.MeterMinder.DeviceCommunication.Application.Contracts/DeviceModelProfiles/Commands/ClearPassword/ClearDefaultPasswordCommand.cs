using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearPassword;

/// <summary>
/// Drops a model's default password. Requires <c>permission.dc.device-model-profiles.keys</c>, and the version the page
/// holds. A device that inherited it and needs one is Pending again.
/// </summary>
/// <remarks>
/// A transition, hidden in the generated views as <c>ClearDefaultKeyCommand</c> is.
/// </remarks>
public sealed record ClearDefaultPasswordCommand(DeviceModelProfileId Id)
    : ICommand<ClearDefaultPasswordCommandResponse>, ITransitionCommand<DeviceModelProfile, DeviceModelProfileId>;
