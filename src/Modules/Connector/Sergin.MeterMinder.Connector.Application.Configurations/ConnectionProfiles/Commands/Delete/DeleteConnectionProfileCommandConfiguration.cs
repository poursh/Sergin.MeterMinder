using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Delete;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles.Commands.Delete;

internal sealed class DeleteConnectionProfileCommandConfiguration : ICommandConfiguration<DeleteConnectionProfileCommand>
{
    public void Configure(CommandConfigurationBuilder<DeleteConnectionProfileCommand> builder) =>
        builder.RequirePermissions(ConnectionProfilePermissions.Manage);
}
