using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.ClearKey;

// Keys, as Set keys: clearing a key changes the key the meter is read with. The key is NotShown, so to the type guard and the
// generated views the command is a transition with only its id; the keys section sends it.
internal sealed class ClearDeviceKeyCommandConfiguration : ICommandConfiguration<ClearDeviceKeyCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearDeviceKeyCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Keys)
            .NotShown(x => x.Key);
}
