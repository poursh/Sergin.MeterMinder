using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.Converters;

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
