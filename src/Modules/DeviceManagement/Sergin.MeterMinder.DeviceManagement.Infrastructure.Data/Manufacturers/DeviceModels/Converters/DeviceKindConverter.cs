using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Manufacturers.DeviceModels.Converters;

internal sealed class DeviceKindConverter : ValueConverter<DeviceKind, string>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public DeviceKindConverter() : this(null) { }

    public DeviceKindConverter(ConverterMappingHints? mappingHints)
        : base(x => x.ToName(), x => DeviceKindNames.Parse(x), defaultHints.With(mappingHints)) { }
}
