using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.ConnectionSettingsAggregate.Converters;

internal sealed class ClientSystemTitleConverter : ValueConverter<ClientSystemTitle, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ClientSystemTitleConverter() : this(null)
    {
    }

    public ClientSystemTitleConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ClientSystemTitle(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
