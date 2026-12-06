using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles.Commands.GetList;

internal sealed class GetMeterProfileListQueryCommandConfiguration : ICommandConfiguration<GetMeterProfileListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetMeterProfileListQueryCommand> builder) =>
        builder.RequirePermissions(MeterProfilePermissions.Read);
}
