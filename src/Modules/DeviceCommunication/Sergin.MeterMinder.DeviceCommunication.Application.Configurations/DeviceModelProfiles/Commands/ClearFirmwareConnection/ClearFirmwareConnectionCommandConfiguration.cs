using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearFirmwareConnection;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.ClearFirmwareConnection;

// As Set firmware connection: Update's right, the version id NotShown.
internal sealed class ClearFirmwareConnectionCommandConfiguration : ICommandConfiguration<ClearFirmwareConnectionCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearFirmwareConnectionCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Update)
            .NotShown(x => x.FirmwareVersionId);
}
