using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class SecurityPolicyConverter : ValueConverter<SecurityPolicy, short>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public SecurityPolicyConverter() : this(null)
    {
    }

    public SecurityPolicyConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new SecurityPolicy((byte)x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
