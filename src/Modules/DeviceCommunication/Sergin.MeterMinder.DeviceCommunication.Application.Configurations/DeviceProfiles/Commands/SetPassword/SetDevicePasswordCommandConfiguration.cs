using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.SetPassword;

// Keys, as Set keys: the password is what the device is signed in to with. It is NotShown, so to the type guard and the
// generated views the command is a transition with nothing but its id.
internal sealed class SetDevicePasswordCommandConfiguration : ICommandConfiguration<SetDevicePasswordCommand>
{
    public void Configure(CommandConfigurationBuilder<SetDevicePasswordCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Keys)
            .NotShown(x => x.Password);
}
