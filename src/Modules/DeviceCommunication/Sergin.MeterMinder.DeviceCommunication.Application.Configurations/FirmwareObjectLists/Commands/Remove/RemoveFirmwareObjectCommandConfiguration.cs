using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Remove;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.Remove;

internal sealed class RemoveFirmwareObjectCommandConfiguration : ICommandConfiguration<RemoveFirmwareObjectCommand>
{
    public void Configure(CommandConfigurationBuilder<RemoveFirmwareObjectCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update)
            .NotShown(x => x.ClassId)
            .NotShown(x => x.Obis);
}
