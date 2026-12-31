using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

internal sealed class DeviceKindConverter : ValueConverter<DeviceKind, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public DeviceKindConverter() : this(null)
    {
    }

    public DeviceKindConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.ToName(),
                convertFromProviderExpression: x => DeviceKindNames.Parse(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
