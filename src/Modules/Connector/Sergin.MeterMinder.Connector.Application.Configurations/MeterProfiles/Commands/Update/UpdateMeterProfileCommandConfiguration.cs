using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.Update;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles.Commands.Update;

internal sealed class UpdateMeterProfileCommandConfiguration : ICommandConfiguration<UpdateMeterProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<UpdateMeterProfileCommand> builder) =>
        builder.RequirePermissions(MeterProfilePermissions.Update);
}
