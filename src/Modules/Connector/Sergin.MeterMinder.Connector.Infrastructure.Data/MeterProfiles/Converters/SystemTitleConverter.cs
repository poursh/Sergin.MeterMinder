using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

internal sealed class SystemTitleConverter : ValueConverter<SystemTitle, byte[]>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public SystemTitleConverter() : this(null)
    {
    }

    public SystemTitleConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new SystemTitle(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
