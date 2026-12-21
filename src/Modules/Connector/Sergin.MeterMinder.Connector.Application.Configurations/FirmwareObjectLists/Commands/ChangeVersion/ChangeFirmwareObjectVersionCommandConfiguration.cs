using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.ChangeVersion;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists.Commands.ChangeVersion;

internal sealed class ChangeFirmwareObjectVersionCommandConfiguration : ICommandConfiguration<ChangeFirmwareObjectVersionCommand>
{
    public void Configure(CommandConfigurationBuilder<ChangeFirmwareObjectVersionCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update)
            .NotShown(x => x.ClassId)
            .NotShown(x => x.Obis)
            .NotShown(x => x.Version);
}
