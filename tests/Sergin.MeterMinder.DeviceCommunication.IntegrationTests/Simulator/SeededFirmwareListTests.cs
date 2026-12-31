using System.Globalization;
using System.Text.RegularExpressions;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

/// <summary>The firmware list <c>dev-seed.sql</c> writes for the simulator's firmware is the object list the simulator really gives.</summary>
public sealed partial class SeededFirmwareListTests
{
    private const string Begin = "-- firmware-objects:begin";
    private const string End = "-- firmware-objects:end";

    [Fact]
    public async Task Seeded_list_equals_the_simulators()
    {
        CosemObjectRow[] seeded = SeededRows();
        CosemObjectRow[] simulated = Assert.Single(await SimulatedObjectLists.ReadAsync(1));

        var comparison = ObjectListComparison.Of(seeded, simulated);

        Assert.True(
            comparison.State == ObjectListState.Matches,
            "dev-seed.sql holds a different object list from the simulator's. Paste these rows between the markers:\n"
            + string.Join("\n", simulated.OrderBy(r => r.ClassId).ThenBy(r => r.Obis, StringComparer.Ordinal).Select(Format)));
    }

    private static string Format(CosemObjectRow row)
        => string.Create(CultureInfo.InvariantCulture, $"  ({row.ClassId}, '{row.Obis}', {row.Version}),");

    private static CosemObjectRow[] SeededRows()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "docker-compose", ".files", "seed", "dev-seed.sql")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        Assert.NotNull(directory);
        string seed = File.ReadAllText(Path.Combine(directory, "docker-compose", ".files", "seed", "dev-seed.sql"));
        int begin = seed.IndexOf(Begin, StringComparison.Ordinal);
        int end = seed.IndexOf(End, StringComparison.Ordinal);
        Assert.True(begin >= 0 && end > begin, $"dev-seed.sql has no {Begin} ... {End} block.");

        return
        [
            .. RowPattern().Matches(seed[(begin + Begin.Length)..end]).Select(m => new CosemObjectRow(
                ushort.Parse(m.Groups["class"].Value, CultureInfo.InvariantCulture),
                m.Groups["obis"].Value,
                byte.Parse(m.Groups["version"].Value, CultureInfo.InvariantCulture))),
        ];
    }

    [GeneratedRegex(@"\(\s*(?<class>\d+)\s*,\s*'(?<obis>[^']+)'\s*,\s*(?<version>\d+)\s*\)")]
    private static partial Regex RowPattern();
}
