using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles.Commands.GetOne;

internal sealed class GetConnectionProfileByIdQueryCommandConfiguration : ICommandConfiguration<GetConnectionProfileByIdQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionProfileByIdQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Read);
}
