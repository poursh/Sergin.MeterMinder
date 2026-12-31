using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.SetPassword;

// Keys, as Set keys: the password is what the device is signed in to with. It is NotShown, so to the type guard and the
// generated views the command is a transition with nothing but its id.
internal sealed class SetDefaultPasswordCommandConfiguration : ICommandConfiguration<SetDefaultPasswordCommand>
{
    public void Configure(CommandConfigurationBuilder<SetDefaultPasswordCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Keys)
            .NotShown(x => x.Password);
}
