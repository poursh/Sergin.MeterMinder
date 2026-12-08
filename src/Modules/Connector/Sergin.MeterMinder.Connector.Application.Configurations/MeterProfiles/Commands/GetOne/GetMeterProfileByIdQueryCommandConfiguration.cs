using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles.Commands.GetOne;

internal sealed class GetMeterProfileByIdQueryCommandConfiguration : ICommandConfiguration<GetMeterProfileByIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetMeterProfileByIdQueryCommand> builder) =>
        builder.RequirePermissions(MeterProfilePermissions.Read);
}
