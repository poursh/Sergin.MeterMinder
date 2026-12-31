using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// A profile's stored object list is read with the read right, like the request history.
internal sealed class GetCosemObjectListQueryCommandConfiguration : ICommandConfiguration<GetCosemObjectListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetCosemObjectListQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead);
}
