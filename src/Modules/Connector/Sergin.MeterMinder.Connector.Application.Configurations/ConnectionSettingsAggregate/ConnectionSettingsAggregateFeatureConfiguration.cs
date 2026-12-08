using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;

internal sealed class ConnectionSettingsAggregateFeatureConfiguration : IAggregateFeatureConfiguration<ConnectionSettings>
{
    public void Configure(AggregateFeatureBuilder<ConnectionSettings> builder) => builder.Audited().SoftDeletable().Versioned()
            .Permissions(ConnectionSettingsPermissions.Read, ConnectionSettingsPermissions.Manage)
            .Texts(ConnectionSettingsTexts.Category)
            .Named(ConnectionSettingsTexts.Singular);
}
