using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.SetKeys;

// Keys only, not Update: setting default keys is its own right. The three keys are NotShown, which makes the command a
// transition with nothing but its id to the type guard and the generated views; the keys section's dialog draws them.
internal sealed class SetDefaultKeysCommandConfiguration : ICommandConfiguration<SetDefaultKeysCommand>
{
    public void Configure(CommandConfigurationBuilder<SetDefaultKeysCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Keys)
            .NotShown(x => x.EncryptionKeyHex)
            .NotShown(x => x.AuthenticationKeyHex)
            .NotShown(x => x.MasterKeyHex);
}
