namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// What a simulated meter remembers. Saved to the state file so frame counters keep increasing across restarts.
/// </summary>
public sealed class MeterState
{
    public uint Serial { get; set; }
    public double StartEnergyWh { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public double LoadWatts { get; set; }
    public TimeSpan ClockOffset { get; set; }

    /// <summary>The meter's own outgoing invocation counter.</summary>
    public uint InvocationCounter { get; set; }

    /// <summary>The highest invocation counter the meter has accepted from the HES.</summary>
    public uint ReceivedInvocationCounter { get; set; }

    public bool InstallationPushSent { get; set; }

    /// <summary>Energy is computed from elapsed time, so a meter does no work between reads.</summary>
    public double EnergyWhAt(DateTimeOffset now) => StartEnergyWh + LoadWatts * (now - StartedAt).TotalHours;

    public DateTimeOffset ClockAt(DateTimeOffset now) => now + ClockOffset;

    /// <summary>A new meter whose load is a seeded ±10% around <paramref name="loadWatts"/>, stable for a serial.</summary>
    public static MeterState CreateNew(uint serial, double loadWatts, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);

#pragma warning disable CA5394, S2245 // simulated load, not security: a seeded generator keeps a meter's load stable
        double variation = new Random(unchecked((int)serial)).NextDouble();
#pragma warning restore CA5394, S2245

        return new MeterState
        {
            Serial = serial,
            StartedAt = time.GetUtcNow(),
            LoadWatts = loadWatts * (0.9 + 0.2 * variation),
        };
    }
}
