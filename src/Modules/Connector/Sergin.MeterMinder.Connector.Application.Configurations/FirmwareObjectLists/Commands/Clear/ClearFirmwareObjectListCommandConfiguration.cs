using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists.Commands.Clear;

internal sealed class ClearFirmwareObjectListCommandConfiguration : ICommandConfiguration<ClearFirmwareObjectListCommand>
{
    public void Configure(CommandConfigurationBuilder<ClearFirmwareObjectListCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update);
}
