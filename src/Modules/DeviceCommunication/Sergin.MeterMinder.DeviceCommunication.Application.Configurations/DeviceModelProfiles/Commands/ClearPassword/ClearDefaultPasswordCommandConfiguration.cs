using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearPassword;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.ClearPassword;

// Keys, as Set password.
internal sealed class ClearDefaultPasswordCommandConfiguration : ICommandConfiguration<ClearDefaultPasswordCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearDefaultPasswordCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Keys);
}
