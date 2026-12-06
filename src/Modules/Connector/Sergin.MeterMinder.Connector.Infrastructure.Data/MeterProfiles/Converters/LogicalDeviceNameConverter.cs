using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

internal sealed class LogicalDeviceNameConverter : ValueConverter<LogicalDeviceName, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public LogicalDeviceNameConverter() : this(null)
    {
    }

    public LogicalDeviceNameConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new LogicalDeviceName(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
