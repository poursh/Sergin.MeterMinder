using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceModelProfiles.Converters;

internal sealed class DeviceModelProfileIdConverter : ValueConverter<DeviceModelProfileId, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public DeviceModelProfileIdConverter() : this(null)
    {
    }

    public DeviceModelProfileIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new DeviceModelProfileId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
