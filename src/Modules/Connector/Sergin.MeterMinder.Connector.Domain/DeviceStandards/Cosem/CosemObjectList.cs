using System.Globalization;

namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

/// <summary>The COSEM objects a device standard lists, found by their OBIS code.</summary>
public sealed class CosemObjectList
{
    private readonly Dictionary<string, CosemObjectDefinition> _byObis;

    /// <exception cref="ArgumentException">Two objects share an OBIS code, or an OBIS code is malformed.</exception>
    public CosemObjectList(IEnumerable<CosemObjectDefinition> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);

        Objects = [.. objects];
        _byObis = new Dictionary<string, CosemObjectDefinition>(Objects.Count, StringComparer.Ordinal);
        foreach (CosemObjectDefinition definition in Objects)
        {
            string? obis = Normalize(definition.Obis);
            if (obis is null)
            {
                throw new ArgumentException($"The object '{definition.Key}' has a malformed OBIS code.", nameof(objects));
            }

            if (!_byObis.TryAdd(obis, definition))
            {
                throw new ArgumentException($"The list has two objects with the OBIS code '{obis}'.", nameof(objects));
            }
        }
    }

    public static CosemObjectList Empty { get; } = new([]);

    public IReadOnlyList<CosemObjectDefinition> Objects { get; }

    /// <summary>The object with <paramref name="obis"/> (<c>A-B:C.D.E.F</c> or <c>A.B.C.D.E.F</c>), or null.</summary>
    public CosemObjectDefinition? Find(string obis)
        => Normalize(obis) is { } key ? _byObis.GetValueOrDefault(key) : null;

    // The domain cannot see the Application.Contracts Obis parser, so this reads the same forms on its own.
    private static string? Normalize(string? text)
    {
        string[] groups = (text ?? string.Empty).Trim().Split('-', ':', '.', '*');
        if (groups.Length != 6)
        {
            return null;
        }

        byte[] bytes = new byte[6];
        for (int i = 0; i < groups.Length; i++)
        {
            if (!byte.TryParse(groups[i], NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return null;
            }
        }

        return string.Create(CultureInfo.InvariantCulture, $"{bytes[0]}-{bytes[1]}:{bytes[2]}.{bytes[3]}.{bytes[4]}.{bytes[5]}");
    }
}
