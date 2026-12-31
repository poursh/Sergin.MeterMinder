using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceStandards;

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

    /// <summary>The text that says what choosing <paramref name="standard"/> means, or null when it has none.</summary>
    /// <exception cref="InvalidOperationException">The standard has a key and no text is declared under it.</exception>
    public static TextDefinition? DescriptionOf(this TextCatalog texts, IDeviceStandard standard)
    {
        ArgumentNullException.ThrowIfNull(standard);

        return OptionalText(texts, standard, standard.DescriptionKey);
    }

    /// <summary>The text that says what a logical device name looks like under <paramref name="standard"/>, or null when it has none.</summary>
    /// <exception cref="InvalidOperationException">The standard has a key and no text is declared under it.</exception>
    public static TextDefinition? LogicalNameHintOf(this TextCatalog texts, IDeviceStandard standard)
    {
        ArgumentNullException.ThrowIfNull(standard);

        return OptionalText(texts, standard, standard.LogicalNameHintKey);
    }

    /// <summary>The text a standard's COSEM object, command, method or class names by <paramref name="key"/>; null when it names none.</summary>
    /// <exception cref="InvalidOperationException">No text is declared under <paramref name="key"/>.</exception>
    public static TextDefinition? CosemTextOf(this TextCatalog texts, string? key)
    {
        ArgumentNullException.ThrowIfNull(texts);

        if (key is null)
        {
            return null;
        }

        return texts.TryGet(key, out TextDefinition? text)
            ? text
            : throw new InvalidOperationException($"A device standard's COSEM object names a text that is not declared: '{key}'.");
    }

    private static TextDefinition? OptionalText(TextCatalog texts, IDeviceStandard standard, string? key)
    {
        ArgumentNullException.ThrowIfNull(texts);

        if (key is null)
        {
            return null;
        }

        return texts.TryGet(key, out TextDefinition? text)
            ? text
            : throw new InvalidOperationException($"The device standard '{standard.Code}' names a text that is not declared: '{key}'.");
    }
}
