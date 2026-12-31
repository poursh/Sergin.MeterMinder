using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

internal sealed class GatewayPhysicalAddressConverter : ValueConverter<GatewayPhysicalAddress, byte[]>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public GatewayPhysicalAddressConverter() : this(null)
    {
    }

    public GatewayPhysicalAddressConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new GatewayPhysicalAddress(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
