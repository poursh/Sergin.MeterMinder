using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels.Converters;

internal sealed class FirmwareVersionIdConverter : ValueConverter<FirmwareVersionId, Guid>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public FirmwareVersionIdConverter() : this(null)
    {
    }

    public FirmwareVersionIdConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new FirmwareVersionId(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
