using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

internal sealed class MeterProfileIdConverter : ValueConverter<MeterProfileId, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public MeterProfileIdConverter() : this(null)
    {
    }

    public MeterProfileIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new MeterProfileId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
