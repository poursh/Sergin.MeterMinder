using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.ConnectionProfiles.Converters;

internal sealed class MaxParallelAssociationsConverter : ValueConverter<MaxParallelAssociations, int>
{
    private static readonly ConverterMappingHints defaultHints = new();

    public MaxParallelAssociationsConverter() : this(null)
    {
    }

    public MaxParallelAssociationsConverter(ConverterMappingHints? mappingHints)
        : base(
                convertToProviderExpression: x => x.Value,
                convertFromProviderExpression: x => new MaxParallelAssociations(x),
                mappingHints: defaultHints.With(mappingHints))
    {
    }
}
