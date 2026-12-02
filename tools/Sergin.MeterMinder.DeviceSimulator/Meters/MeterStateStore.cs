using System.Text.Json;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>Saves and loads every meter's state as one JSON file.</summary>
public sealed class MeterStateStore(string path)
{
    private static readonly JsonSerializerOptions options = new() { WriteIndented = true };

    public IReadOnlyDictionary<uint, MeterState> Load()
    {
        if (!File.Exists(path))
        {
            return new Dictionary<uint, MeterState>();
        }

        using FileStream stream = File.OpenRead(path);
        List<MeterState> states = JsonSerializer.Deserialize<List<MeterState>>(stream, options) ?? [];

        return states.ToDictionary(state => state.Serial);
    }

    /// <summary>Writes a temporary file and moves it over the old one, so a crash mid-write keeps the old state.</summary>
    public void Save(IEnumerable<MeterState> states)
    {
        string temporary = path + ".tmp";

        using (FileStream stream = File.Create(temporary))
        {
            JsonSerializer.Serialize(stream, states.ToList(), options);
        }

        File.Move(temporary, path, overwrite: true);
    }
}
