using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels.Converters;

internal sealed class FirmwareVersionNoteConverter : ValueConverter<FirmwareVersionNote?, string?>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public FirmwareVersionNoteConverter() : this(null)
    {
    }

    public FirmwareVersionNoteConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x == null ? null : x.Value,
                convertFromProviderExpression: x => x == null ? null : new FirmwareVersionNote(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
