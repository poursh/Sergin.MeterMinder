using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

internal sealed class GatewayNetworkIdConverter : ValueConverter<GatewayNetworkId, byte>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public GatewayNetworkIdConverter() : this(null)
    {
    }

    public GatewayNetworkIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new GatewayNetworkId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
