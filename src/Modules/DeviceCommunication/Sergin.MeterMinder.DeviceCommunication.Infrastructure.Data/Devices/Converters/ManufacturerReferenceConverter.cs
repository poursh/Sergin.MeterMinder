using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

internal sealed class ManufacturerReferenceConverter : ValueConverter<ManufacturerReference, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public ManufacturerReferenceConverter() : this(null)
    {
    }

    public ManufacturerReferenceConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new ManufacturerReference(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
