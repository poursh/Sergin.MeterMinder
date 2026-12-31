using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.Create;

internal sealed class CreateFirmwareObjectListCommandConfiguration : ICommandConfiguration<CreateFirmwareObjectListCommand>
{
    public void Configure(CommandConfigurationBuilder<CreateFirmwareObjectListCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update)
            .NotShown(x => x.FirmwareVersionId)
            .NotShown(x => x.DeviceProfileId)
            .NotShown(x => x.FromStandard);
}
