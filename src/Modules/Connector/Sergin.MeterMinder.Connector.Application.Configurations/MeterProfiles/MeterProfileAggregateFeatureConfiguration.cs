using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;

// Soft deletion is what retires a profile: device_id, logical_device_name and system_title are unique among live rows,
// so a device recreated with the same id opens a new profile under the same name.
internal sealed class MeterProfileAggregateFeatureConfiguration : IAggregateFeatureConfiguration<MeterProfile>
{
    public void Configure(AggregateFeatureBuilder<MeterProfile> builder) => builder.Audited().SoftDeletable().Versioned()
        .Permissions(MeterProfilePermissions.Read, MeterProfilePermissions.Update, MeterProfilePermissions.Keys)
        .Texts(MeterProfileTexts.Category)
        .Named(MeterProfileTexts.Singular);
}
