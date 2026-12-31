using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class ConnectionProfileIdConverter : ValueConverter<ConnectionProfileId, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ConnectionProfileIdConverter() : this(null)
    {
    }

    public ConnectionProfileIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ConnectionProfileId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
