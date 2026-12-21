using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels.Converters;

internal sealed class FirmwareVersionTextConverter : ValueConverter<FirmwareVersionText, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public FirmwareVersionTextConverter() : this(null)
    {
    }

    public FirmwareVersionTextConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new FirmwareVersionText(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
