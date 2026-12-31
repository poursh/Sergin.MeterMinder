using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

internal sealed class DeviceModelReferenceConverter : ValueConverter<DeviceModelReference, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public DeviceModelReferenceConverter() : this(null)
    {
    }

    public DeviceModelReferenceConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new DeviceModelReference(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
