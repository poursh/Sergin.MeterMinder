using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

internal sealed class DeviceProfileIdConverter : ValueConverter<DeviceProfileId, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public DeviceProfileIdConverter() : this(null)
    {
    }

    public DeviceProfileIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new DeviceProfileId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
