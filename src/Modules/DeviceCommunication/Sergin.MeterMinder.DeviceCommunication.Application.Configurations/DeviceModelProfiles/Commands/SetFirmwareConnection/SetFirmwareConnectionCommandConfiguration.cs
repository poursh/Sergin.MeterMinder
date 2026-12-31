using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetFirmwareConnection;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles.Commands.SetFirmwareConnection;

// Update's right, as the model's connection profile it refines. The two ids are NotShown, which makes the command a
// transition with only its id to the type guard and the generated views; the model's Connection panel sends it.
internal sealed class SetFirmwareConnectionCommandConfiguration : ICommandConfiguration<SetFirmwareConnectionCommand>
{
    public void Configure(CommandConfigurationBuilder<SetFirmwareConnectionCommand> builder) =>
        builder.RequirePermissions(DeviceModelProfilePermissions.Update)
            .NotShown(x => x.FirmwareVersionId)
            .NotShown(x => x.ConnectionProfileId);
}
