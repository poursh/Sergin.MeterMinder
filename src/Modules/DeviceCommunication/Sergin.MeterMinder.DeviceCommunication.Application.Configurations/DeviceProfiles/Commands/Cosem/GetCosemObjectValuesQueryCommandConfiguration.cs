using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// An object's latest values are read with the read right, like the request history.
internal sealed class GetCosemObjectValuesQueryCommandConfiguration : ICommandConfiguration<GetCosemObjectValuesQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetCosemObjectValuesQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead);
}
