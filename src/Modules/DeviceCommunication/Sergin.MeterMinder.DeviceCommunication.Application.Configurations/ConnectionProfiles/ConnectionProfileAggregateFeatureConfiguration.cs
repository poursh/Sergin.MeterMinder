using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;

internal sealed class ConnectionProfilesFeatureConfiguration : IAggregateFeatureConfiguration<ConnectionProfile>
{
    public void Configure(AggregateFeatureBuilder<ConnectionProfile> builder) => builder.Audited().SoftDeletable().Versioned()
            .Permissions(ConnectionProfilePermissions.Read, ConnectionProfilePermissions.Manage)
            .Texts(ConnectionProfileTexts.Category)
            .Named(ConnectionProfileTexts.Singular);
}
