using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;

/// <summary>
/// Drops one of a model's default keys. Requires <c>permission.cn.device-model-profiles.keys</c>, and the version the page
/// holds. A device that inherited it has no such key until one is set, so it is Pending again.
/// </summary>
/// <remarks>A transition with its key <c>NotShown</c>: hidden in the generated views, sent by the detail's keys section.</remarks>
public sealed record ClearDefaultKeyCommand(DeviceModelProfileId Id, DeviceKeyKind Key)
    : ICommand<ClearDefaultKeyCommandResponse>, ITransitionCommand<DeviceModelProfile, DeviceModelProfileId>;
