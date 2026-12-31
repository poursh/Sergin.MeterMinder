using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;

internal sealed class DeviceModelProfileAggregateFeatureConfiguration : IAggregateFeatureConfiguration<DeviceModelProfile>
{
    public void Configure(AggregateFeatureBuilder<DeviceModelProfile> builder) => builder.Audited().SoftDeletable().Versioned()
        .Permissions(DeviceModelProfilePermissions.Read, DeviceModelProfilePermissions.Update, DeviceModelProfilePermissions.Keys)
        .Texts(DeviceModelProfileTexts.Category)
        .Named(DeviceModelProfileTexts.Singular);
}
