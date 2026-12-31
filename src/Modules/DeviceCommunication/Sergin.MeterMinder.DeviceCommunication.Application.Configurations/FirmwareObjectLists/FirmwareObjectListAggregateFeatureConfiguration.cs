using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;

// Not soft deletable: a deleted list is gone, and a removed firmware hides its list. Not scoped: a firmware version is model
// catalog data, as a device model profile is.
internal sealed class FirmwareObjectListAggregateFeatureConfiguration : IAggregateFeatureConfiguration<FirmwareObjectList>
{
    public void Configure(AggregateFeatureBuilder<FirmwareObjectList> builder) => builder.Audited().Versioned()
        .Permissions(FirmwareObjectListPermissions.Update)
        .Texts(FirmwareObjectListTexts.Category)
        .Named(FirmwareObjectListTexts.Singular);
}
