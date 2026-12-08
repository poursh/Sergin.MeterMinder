using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

internal sealed class DeviceReferenceConverter : ValueConverter<DeviceReference, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public DeviceReferenceConverter() : this(null)
    {
    }

    public DeviceReferenceConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new DeviceReference(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
