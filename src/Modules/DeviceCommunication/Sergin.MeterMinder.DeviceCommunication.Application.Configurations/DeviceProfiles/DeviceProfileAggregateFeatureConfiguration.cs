using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;

// Soft deletion is what retires a profile: device_id, logical_device_name and system_title are unique among live rows,
// so a device recreated with the same id opens a new profile under the same name.
internal sealed class DeviceProfileAggregateFeatureConfiguration : IAggregateFeatureConfiguration<DeviceProfile>
{
    public void Configure(AggregateFeatureBuilder<DeviceProfile> builder) => builder.Audited().SoftDeletable().Versioned()
        .Permissions(
            DeviceProfilePermissions.Read,
            DeviceProfilePermissions.Update,
            DeviceProfilePermissions.Keys,
            DeviceProfilePermissions.CosemRead,
            DeviceProfilePermissions.CosemWrite,
            DeviceProfilePermissions.CosemFreeForm)
        .Texts(DeviceProfileTexts.Category)
        .Named(DeviceProfileTexts.Singular);
}
