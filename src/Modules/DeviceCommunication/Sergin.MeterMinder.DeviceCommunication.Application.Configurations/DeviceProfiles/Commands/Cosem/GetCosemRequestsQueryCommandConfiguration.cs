using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles.Commands.Cosem;

// A profile's COSEM requests are read with the read right. The run and the paging are the page's, never fields a person fills in.
internal sealed class GetCosemRequestsQueryCommandConfiguration : ICommandConfiguration<GetCosemRequestsQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetCosemRequestsQueryCommand> builder) =>
        builder.RequirePermissions(DeviceProfilePermissions.CosemRead)
            .NotShown(x => x.RunId)
            .NotShown(x => x.Page)
            .NotShown(x => x.PageSize);
}
