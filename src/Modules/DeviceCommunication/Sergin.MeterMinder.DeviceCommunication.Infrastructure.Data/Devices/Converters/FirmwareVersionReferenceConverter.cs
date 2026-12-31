using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Devices.Converters;

internal sealed class FirmwareVersionReferenceConverter : ValueConverter<FirmwareVersionReference, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public FirmwareVersionReferenceConverter() : this(null)
    {
    }

    public FirmwareVersionReferenceConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new FirmwareVersionReference(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
