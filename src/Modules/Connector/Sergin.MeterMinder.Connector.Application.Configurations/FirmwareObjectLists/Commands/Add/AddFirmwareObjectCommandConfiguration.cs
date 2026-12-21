using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Add;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists.Commands.Add;

internal sealed class AddFirmwareObjectCommandConfiguration : ICommandConfiguration<AddFirmwareObjectCommand>
{
    public void Configure(CommandConfigurationBuilder<AddFirmwareObjectCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update)
            .NotShown(x => x.ClassId)
            .NotShown(x => x.Obis)
            .NotShown(x => x.Version);
}
