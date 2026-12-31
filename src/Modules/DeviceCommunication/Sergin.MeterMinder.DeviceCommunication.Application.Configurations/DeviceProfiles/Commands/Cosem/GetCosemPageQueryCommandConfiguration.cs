using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// Opening the COSEM commands page is the read right. Untyped (it names a DeviceManagement device), so checked on the current
// scope, where DeviceManagement checks its own read as well. The id is the route's, never a field a person fills in.
internal sealed class GetCosemPageQueryCommandConfiguration : ICommandConfiguration<GetCosemPageQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetCosemPageQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .Texts(DeviceProfileTexts.Category)
            .NotShown(x => x.DmDeviceId);
}
