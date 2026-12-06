using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionSettingsAggregate.Converters;

internal sealed class ConnectionSettingsNameConverter : ValueConverter<ConnectionSettingsName, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ConnectionSettingsNameConverter() : this(null)
    {
    }

    public ConnectionSettingsNameConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ConnectionSettingsName(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
