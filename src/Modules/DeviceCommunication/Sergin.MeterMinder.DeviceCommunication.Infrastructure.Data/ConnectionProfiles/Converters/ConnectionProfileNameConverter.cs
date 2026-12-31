using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class ConnectionProfileNameConverter : ValueConverter<ConnectionProfileName, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ConnectionProfileNameConverter() : this(null)
    {
    }

    public ConnectionProfileNameConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ConnectionProfileName(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
