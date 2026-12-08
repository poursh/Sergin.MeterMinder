using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionSettingsAggregate.Converters;

internal sealed class ConnectionSettingsIdConverter : ValueConverter<ConnectionSettingsId, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ConnectionSettingsIdConverter() : this(null)
    {
    }

    public ConnectionSettingsIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ConnectionSettingsId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
