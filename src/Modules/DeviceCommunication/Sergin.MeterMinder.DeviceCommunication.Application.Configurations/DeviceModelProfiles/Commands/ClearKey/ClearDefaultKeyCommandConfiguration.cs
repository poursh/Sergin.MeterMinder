using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.ClearKey;

// Keys, as Set default keys. The key is NotShown, so to the type guard and the generated views the command is a transition
// with only its id; the keys section sends it.
internal sealed class ClearDefaultKeyCommandConfiguration : ICommandConfiguration<ClearDefaultKeyCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearDefaultKeyCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Keys)
            .NotShown(x => x.Key);
}
