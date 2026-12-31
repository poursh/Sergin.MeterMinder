namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

/// <summary>The COSEM requests a device standard offers, by key.</summary>
public sealed class CosemCatalog
{
    private readonly Dictionary<string, CosemCatalogEntry> _byKey;

    /// <exception cref="ArgumentException">Two entries share a key.</exception>
    public CosemCatalog(IEnumerable<CosemCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        Entries = [.. entries];
        _byKey = new Dictionary<string, CosemCatalogEntry>(Entries.Count, StringComparer.Ordinal);
        foreach (CosemCatalogEntry entry in Entries)
        {
            if (!_byKey.TryAdd(entry.Key, entry))
            {
                throw new ArgumentException($"The catalog has two entries with the key '{entry.Key}'.", nameof(entries));
            }
        }
    }

    public static CosemCatalog Empty { get; } = new([]);

    public IReadOnlyList<CosemCatalogEntry> Entries { get; }

    public CosemCatalogEntry? Find(string key) => _byKey.GetValueOrDefault(key);
}
