using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class ClockTimeZoneConverter : ValueConverter<ClockTimeZone, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ClockTimeZoneConverter() : this(null)
    {
    }

    public ClockTimeZoneConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ClockTimeZone(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
