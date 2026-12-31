using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.Delete;

internal sealed class DeleteFirmwareObjectListCommandConfiguration : ICommandConfiguration<DeleteFirmwareObjectListCommand>
{
    public void Configure(CommandConfigurationBuilder<DeleteFirmwareObjectListCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update);
}
