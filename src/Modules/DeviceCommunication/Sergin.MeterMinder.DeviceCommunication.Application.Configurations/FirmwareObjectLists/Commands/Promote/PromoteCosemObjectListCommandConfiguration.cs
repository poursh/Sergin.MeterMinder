using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Promote;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists.Commands.Promote;

// The read right on the device is checked by the validator, on the device's scope.
internal sealed class PromoteCosemObjectListCommandConfiguration : ICommandConfiguration<PromoteCosemObjectListCommand>
{
    public void Configure(CommandConfigurationBuilder<PromoteCosemObjectListCommand> builder) =>
        builder.RequirePermissions(FirmwareObjectListPermissions.Update)
            .NotShown(x => x.DeviceProfileId);
}
