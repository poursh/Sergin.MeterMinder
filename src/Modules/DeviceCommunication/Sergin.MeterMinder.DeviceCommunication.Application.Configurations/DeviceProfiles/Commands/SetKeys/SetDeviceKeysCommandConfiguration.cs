using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetKeys;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.SetKeys;

// Keys only, not Update: entering keys is its own right. The three keys are NotShown, which makes the command a
// transition with nothing but its id to the type guard and the generated views; the Set keys dialog draws them.
internal sealed class SetDeviceKeysCommandConfiguration : ICommandConfiguration<SetDeviceKeysCommand>
{
    public void Configure(CommandConfigurationBuilder<SetDeviceKeysCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Keys)
            .NotShown(x => x.EncryptionKeyHex)
            .NotShown(x => x.AuthenticationKeyHex)
            .NotShown(x => x.MasterKeyHex);
}
