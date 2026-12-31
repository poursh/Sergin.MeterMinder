using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.ClearConnectionProfile;

// Update, as the edit form that chooses one.
internal sealed class ClearDeviceConnectionProfileCommandConfiguration : ICommandConfiguration<ClearDeviceConnectionProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearDeviceConnectionProfileCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.Update);
}
