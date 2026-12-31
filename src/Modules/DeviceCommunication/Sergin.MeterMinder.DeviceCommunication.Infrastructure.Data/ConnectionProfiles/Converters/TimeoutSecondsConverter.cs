using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class TimeoutSecondsConverter : ValueConverter<TimeoutSeconds, int>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public TimeoutSecondsConverter() : this(null)
    {
    }

    public TimeoutSecondsConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new TimeoutSeconds(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
