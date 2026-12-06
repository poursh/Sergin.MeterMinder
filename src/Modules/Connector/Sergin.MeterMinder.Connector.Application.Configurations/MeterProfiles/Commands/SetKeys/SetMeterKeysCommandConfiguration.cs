using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.SetKeys;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles.Commands.SetKeys;

// Keys only, not Update: entering keys is its own right. The three keys are NotShown, which makes the command a
// transition with nothing but its id to the type guard and the generated views; the Set keys dialog draws them.
internal sealed class SetMeterKeysCommandConfiguration : ICommandConfiguration<SetMeterKeysCommand>
{
    public void Configure(CommandConfigurationBuilder<SetMeterKeysCommand> builder) =>
        builder.RequirePermissions(MeterProfilePermissions.Keys)
            .NotShown(x => x.EncryptionKeyHex)
            .NotShown(x => x.AuthenticationKeyHex)
            .NotShown(x => x.MasterKeyHex);
}
