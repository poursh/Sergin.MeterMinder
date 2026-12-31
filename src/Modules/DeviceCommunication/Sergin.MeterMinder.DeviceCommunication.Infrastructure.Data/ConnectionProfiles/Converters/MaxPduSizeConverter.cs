using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class MaxPduSizeConverter : ValueConverter<MaxPduSize, int>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public MaxPduSizeConverter() : this(null)
    {
    }

    public MaxPduSizeConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new MaxPduSize((ushort)x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
