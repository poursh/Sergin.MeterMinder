using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;

internal sealed class ConnectionProfilesFeatureConfiguration : IAggregateFeatureConfiguration<ConnectionProfile>
{
    public void Configure(AggregateFeatureBuilder<ConnectionProfile> builder) => builder.Audited().SoftDeletable().Versioned()
            .Permissions(ConnectionProfilePermissions.Read, ConnectionProfilePermissions.Manage)
            .Texts(ConnectionProfileTexts.Category)
            .Named(ConnectionProfileTexts.Singular);
}
