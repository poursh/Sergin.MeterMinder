using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class ClientSapConverter : ValueConverter<ClientSap, int>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ClientSapConverter() : this(null)
    {
    }

    public ClientSapConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ClientSap((ushort)x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
