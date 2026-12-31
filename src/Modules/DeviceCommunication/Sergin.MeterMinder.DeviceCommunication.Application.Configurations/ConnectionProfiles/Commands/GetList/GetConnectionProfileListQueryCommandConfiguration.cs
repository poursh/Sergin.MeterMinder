using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles.Commands.GetList;

internal sealed class GetConnectionProfileListQueryCommandConfiguration : ICommandConfiguration<GetConnectionProfileListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetConnectionProfileListQueryCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Read);
}
