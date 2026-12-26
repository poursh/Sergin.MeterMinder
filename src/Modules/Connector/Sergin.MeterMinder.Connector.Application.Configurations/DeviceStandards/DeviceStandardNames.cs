using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceStandards;

public static class DeviceStandardNames
{
    /// <summary>The text that names <paramref name="standard"/> to a person.</summary>
    /// <exception cref="InvalidOperationException">No text is declared under the standard's key.</exception>
    public static TextDefinition NameOf(this TextCatalog texts, IDeviceStandard standard)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(standard);

        return texts.TryGet(standard.NameKey, out TextDefinition? name)
            ? name
            : throw new InvalidOperationException($"The device standard '{standard.Code}' has no name: no text '{standard.NameKey}' is declared.");
    }
}
